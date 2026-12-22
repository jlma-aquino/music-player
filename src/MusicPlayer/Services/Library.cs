using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;

namespace MusicPlayer.Services;

/// <summary>
/// Biblioteca: as músicas das pastas escolhidas (com subpastas).
/// - Guarda as tags em cache (library.json), então abrir o app não relê todos os arquivos.
/// - Ao abrir, confere as pastas e só relê arquivos novos ou alterados (tamanho/data).
/// - Enquanto o app está aberto, observa as pastas e reage a arquivos criados, apagados ou renomeados.
/// </summary>
public sealed class Library : ObservableObject, IDisposable
{
    private static readonly string CacheFile = AppPaths.DataFile("library.json");

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly HashSet<string> _inLibrary = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _pendingLock = new();
    private readonly DispatcherTimer _debounce;
    private readonly SemaphoreSlim _scanLock = new(1, 1);

    public ObservableCollection<string> Folders { get; } = [];
    public ObservableCollection<Track> Tracks { get; } = [];

    private string _status = "";
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    private bool _isScanning;
    public bool IsScanning
    {
        get => _isScanning;
        private set => Set(ref _isScanning, value);
    }

    public Library()
    {
        // Espera os eventos "assentarem" (um download gera vários) antes de processar.
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _debounce.Tick += async (_, _) =>
        {
            _debounce.Stop();
            await ProcessPendingAsync();
        };
    }

    #region Cache

    public void LoadCache()
    {
        LibraryData? data = null;
        try
        {
            if (File.Exists(CacheFile))
                data = JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(CacheFile));
        }
        catch { }
        if (data is null) return;

        foreach (var folder in data.Folders)
            if (!Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) Folders.Add(folder);

        foreach (var c in data.Tracks)
        {
            if (!IsInFolders(c.Path) || !_inLibrary.Add(c.Path)) continue;
            Tracks.Add(TrackCache.AddOrUpdate(c.Path, c.ToInfo()));
        }
    }

    public void SaveCache()
    {
        try
        {
            var data = new LibraryData
            {
                Folders = Folders.ToList(),
                Tracks = Tracks.Select(CachedTrack.From).ToList(),
            };
            AppPaths.WriteAllTextAtomic(CacheFile, JsonSerializer.Serialize(data));
        }
        catch { }
    }

    #endregion

    #region Pastas

    /// <summary>Começa a observar as pastas e confere se algo mudou desde a última vez.</summary>
    public async Task StartAsync()
    {
        foreach (var folder in Folders) StartWatcher(folder);
        await RescanAllAsync();
    }

    public Task RescanAllAsync() => ScanAsync(Folders.ToList(), []);

    public async Task AddFolderAsync(string folder)
    {
        folder = Normalize(folder);
        if (Folders.Any(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase) || IsUnder(folder, f)))
        {
            Status = $"\"{folder}\" já faz parte da biblioteca.";
            return;
        }

        // Se a nova pasta contém pastas já cadastradas, ela as substitui.
        foreach (var inner in Folders.Where(f => IsUnder(f, folder)).ToList())
        {
            StopWatcher(inner);
            Folders.Remove(inner);
        }

        Folders.Add(folder);
        StartWatcher(folder);
        await ScanAsync([folder], []);
    }

    /// <summary>Tira a pasta da biblioteca. Os arquivos não são apagados.</summary>
    public void RemoveFolder(string folder)
    {
        StopWatcher(folder);
        Folders.Remove(folder);
        RemoveTracks(t => !IsInFolders(t.FilePath));
        SaveCache();
    }

    public bool IsInFolders(string path) => Folders.Any(f => IsUnder(path, f));

    private static bool IsUnder(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string folder) => Path.GetFullPath(folder).TrimEnd('\\');

    #endregion

    #region Leitura

    /// <summary>
    /// Confere as pastas (roots) e arquivos avulsos: adiciona os novos, relê os alterados e
    /// remove da biblioteca o que sumiu de dentro das pastas conferidas.
    /// </summary>
    private async Task ScanAsync(IReadOnlyList<string> roots, IReadOnlyList<string> files)
    {
        await _scanLock.WaitAsync();
        try
        {
            // Pasta inacessível (ex.: HD externo desconectado): não mexe nas músicas dela.
            var available = roots.Where(r => Directory.Exists(r) && IsInFoldersOrIs(r)).ToList();
            var looseFiles = files.Where(f => Track.IsSupported(f) && IsInFolders(f)).ToList();
            if (available.Count == 0 && looseFiles.Count == 0) return;

            IsScanning = true;
            Status = "Procurando músicas…";

            var found = await Task.Run(() => available.SelectMany(AudioFiles.Enumerate)
                .Concat(looseFiles)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(FileStamp.TryRead)
                .OfType<FileStamp>()
                .ToList());

            var toRead = found
                .Where(f => TrackCache.Find(f.Path) is not { } t || t.FileSize != f.Size || t.ModifiedUtc != f.Modified)
                .Select(f => f.Path)
                .ToList();

            if (toRead.Count > 0)
            {
                var progress = new Progress<int>(n => Status = $"Lendo músicas… {n} de {toRead.Count}");
                var infos = await Task.Run(() => TrackCache.ReadMany(toRead, progress));
                foreach (var (path, info) in infos) TrackCache.AddOrUpdate(path, info);
            }

            foreach (var f in found)
                if (_inLibrary.Add(f.Path)) Tracks.Add(TrackCache.Find(f.Path)!);

            if (available.Count > 0)
            {
                var foundSet = found.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                RemoveTracks(t => available.Any(r => IsUnder(t.FilePath, r)) && !foundSet.Contains(t.FilePath));
            }

            SaveCache();
        }
        finally
        {
            IsScanning = false;
            Status = "";
            _scanLock.Release();
        }
    }

    private bool IsInFoldersOrIs(string path) =>
        Folders.Contains(path, StringComparer.OrdinalIgnoreCase) || IsInFolders(path);

    private void RemoveTracks(Func<Track, bool> predicate)
    {
        foreach (var t in Tracks.Where(predicate).ToList())
        {
            Tracks.Remove(t);
            _inLibrary.Remove(t.FilePath);
        }
    }

    #endregion

    #region Mover e apagar arquivos

    /// <summary>
    /// Move arquivos para outras pastas e atualiza os caminhos. Espera a leitura das pastas terminar,
    /// para ela não confundir uma música movida com uma apagada. Devolve quantas moveu.
    /// </summary>
    /// <param name="releaseFiles">Chamado logo antes de mover (o player solta o arquivo que está tocando).</param>
    public async Task<int> MoveFilesAsync(IReadOnlyList<(Track Track, string Folder)> moves, Action releaseFiles)
    {
        if (moves.Count == 0) return 0;
        await _scanLock.WaitAsync();
        try
        {
            releaseFiles();
            var plan = moves.Select(m => (m.Track, From: m.Track.FilePath, m.Folder)).ToList();
            var done = await Task.Run(() => plan
                .Select(p => (p.Track, NewPath: MusicFolders.TryMove(p.From, p.Folder)))
                .Where(p => p.NewPath is not null)
                .ToList());
            foreach (var (track, newPath) in done)
            {
                if (_inLibrary.Remove(track.FilePath)) _inLibrary.Add(newPath!);
                TrackCache.Move(track, newPath!);
            }
            if (done.Count > 0) SaveCache();
            return done.Count;
        }
        finally
        {
            _scanLock.Release();
        }
    }

    /// <summary>Tira da biblioteca músicas cujos arquivos acabaram de ser apagados pelo app.</summary>
    public void OnDeleted(IReadOnlyCollection<Track> tracks)
    {
        var set = tracks.ToHashSet();
        RemoveTracks(set.Contains);
        foreach (var t in set) TrackCache.Forget(t);
        SaveCache();
    }

    #endregion

    #region Monitoramento

    private void StartWatcher(string folder)
    {
        if (_watchers.ContainsKey(folder) || !Directory.Exists(folder)) return;
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                               NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += (_, e) => Enqueue(e.FullPath);
            watcher.Changed += (_, e) => Enqueue(e.FullPath);
            watcher.Deleted += (_, e) => Enqueue(e.FullPath);
            watcher.Renamed += (_, e) => { Enqueue(e.OldFullPath); Enqueue(e.FullPath); };
            watcher.Error += (_, _) => Enqueue(folder); // muitos eventos de uma vez: confere a pasta toda
            watcher.EnableRaisingEvents = true;
            _watchers[folder] = watcher;
        }
        catch { }
    }

    private void StopWatcher(string folder)
    {
        if (_watchers.Remove(folder, out var watcher)) watcher.Dispose();
    }

    /// <summary>Chamado nas threads do FileSystemWatcher.</summary>
    private void Enqueue(string path)
    {
        lock (_pendingLock) _pending.Add(path);
        _dispatcher.BeginInvoke(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        });
    }

    private async Task ProcessPendingAsync()
    {
        string[] batch;
        lock (_pendingLock)
        {
            batch = _pending.ToArray();
            _pending.Clear();
        }
        if (batch.Length == 0) return;

        var (dirs, files, gone) = await Task.Run(() =>
        {
            var d = new List<string>();
            var f = new List<string>();
            var g = new List<string>();
            foreach (var p in batch)
            {
                if (Directory.Exists(p)) d.Add(p);
                else if (File.Exists(p)) f.Add(p);
                else g.Add(p);
            }
            // Pasta dentro de outra pasta da lista: a de fora já cobre.
            d = d.Where(x => !d.Any(y => !ReferenceEquals(x, y) && IsUnder(x, y))).ToList();
            return (d, f, g);
        });

        if (gone.Count > 0)
        {
            RemoveTracks(t => gone.Any(g => t.FilePath.Equals(g, StringComparison.OrdinalIgnoreCase) || IsUnder(t.FilePath, g)));
            if (dirs.Count == 0 && files.Count == 0) SaveCache();
        }
        if (dirs.Count > 0 || files.Count > 0) await ScanAsync(dirs, files);
    }

    #endregion

    public void Dispose()
    {
        _debounce.Stop();
        foreach (var w in _watchers.Values) w.Dispose();
        _watchers.Clear();
    }

    private sealed record FileStamp(string Path, long Size, DateTime Modified)
    {
        public static FileStamp? TryRead(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                return fi.Exists ? new FileStamp(fi.FullName, fi.Length, fi.LastWriteTimeUtc) : null;
            }
            catch
            {
                return null;
            }
        }
    }

    private sealed class LibraryData
    {
        public List<string> Folders { get; set; } = [];
        public List<CachedTrack> Tracks { get; set; } = [];
    }

    private sealed class CachedTrack
    {
        public string Path { get; set; } = "";
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
        public string Album { get; set; } = "";
        public long DurationMs { get; set; }
        public long Size { get; set; }
        public DateTime Modified { get; set; }

        public static CachedTrack From(Track t) => new()
        {
            Path = t.FilePath,
            Title = t.Title,
            Artist = t.Artist,
            Album = t.Album,
            DurationMs = (long)t.Duration.TotalMilliseconds,
            Size = t.FileSize,
            Modified = t.ModifiedUtc,
        };

        public TrackInfo ToInfo() =>
            new(Title, Artist, Album, TimeSpan.FromMilliseconds(DurationMs), Size, DateTime.SpecifyKind(Modified, DateTimeKind.Utc));
    }
}
