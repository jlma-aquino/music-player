using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Threading;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;

namespace MusicPlayer.Services;

public enum DownloadState { Queued, Searching, Downloading, Converting, Done, Failed, Canceled }

/// <summary>Uma música na fila de downloads.</summary>
public sealed class DownloadJob : ObservableObject
{
    /// <summary>Link do vídeo. Nulo quando a música veio do Spotify e ainda precisa ser procurada.</summary>
    public string? Url { get; set; }
    /// <summary>Artista/título conhecidos (Spotify): usados na busca e gravados nas tags.</summary>
    public string? KnownArtist { get; init; }
    public string? KnownTitle { get; init; }
    public int KnownDurationSeconds { get; init; }
    public Playlist? Playlist { get; init; }
    /// <summary>Lote (um link) e posição dentro dele: mantém a ordem da playlist mesmo baixando em paralelo.</summary>
    public int Batch { get; init; }
    public int SourceIndex { get; init; }
    public string? FilePath { get; set; }
    /// <summary>A música já na biblioteca (o arquivo pode mudar de pasta depois do download).</summary>
    public Track? Track { get; set; }
    internal CancellationTokenSource? Cancellation { get; set; }

    private string _title = "";
    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    private DownloadState _state;
    public DownloadState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(IsActive));
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(CanRetry));
            OnPropertyChanged(nameof(IsIndeterminate));
        }
    }

    private double _progress;
    public double Progress
    {
        get => _progress;
        set
        {
            if (Set(ref _progress, value)) OnPropertyChanged(nameof(IsIndeterminate));
        }
    }

    private string _detail = "";
    public string Detail
    {
        get => _detail;
        set
        {
            if (Set(ref _detail, value)) OnPropertyChanged(nameof(StatusText));
        }
    }

    public bool IsActive => State is DownloadState.Searching or DownloadState.Downloading or DownloadState.Converting;
    public bool IsIndeterminate => State is DownloadState.Searching or DownloadState.Converting ||
                                   (State is DownloadState.Downloading && Progress <= 0);
    public bool CanCancel => State is DownloadState.Queued || IsActive;
    public bool CanRetry => State is DownloadState.Failed or DownloadState.Canceled;

    public string StatusText => State switch
    {
        DownloadState.Queued => "Na fila",
        DownloadState.Searching => "Procurando no YouTube…",
        DownloadState.Downloading => string.IsNullOrEmpty(Detail) ? "Preparando…" : $"Baixando · {Detail}",
        DownloadState.Converting => "Convertendo para MP3…",
        DownloadState.Done => Playlist is null ? "Pronto" : $"Pronto · em \"{Playlist.Name}\"",
        DownloadState.Failed => $"Erro: {Detail}",
        DownloadState.Canceled => "Cancelado",
        _ => "",
    };
}

/// <summary>Resultado de ler um link: o nome (de playlist/álbum, se houver) e as músicas.</summary>
public sealed record LinkContents(string? CollectionName, IReadOnlyList<DownloadJob> Jobs);

/// <summary>
/// Fila de downloads com yt-dlp: uma música por vez, MP3 com capa e tags.
/// Arquivos intermediários ficam na pasta de trabalho; só o MP3 final vai para a pasta de músicas.
/// </summary>
public sealed class Downloader
{
    private const string ProgressPrefix = "@@P ";
    private const string FilePrefix = "@@FILE ";
    private const string TitlePrefix = "@@TITLE ";

    private readonly ToolManager _tools;
    private readonly Func<DownloadJob, string> _targetFolder;
    private readonly Func<DownloadJob, Task> _completed;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    /// <summary>Downloads ao mesmo tempo. Cada um passa ~15 s procurando/preparando; 3 em paralelo dá ~3x mais rápido.</summary>
    private const int MaxParallel = 3;
    private int _running;
    private int _batchCounter;

    public Downloader(ToolManager tools, Func<DownloadJob, string> targetFolder, Func<DownloadJob, Task> completed)
    {
        _tools = tools;
        _targetFolder = targetFolder;
        _completed = completed;
    }

    public ObservableCollection<DownloadJob> Jobs { get; } = [];

    #region Ler links

    /// <summary>Link do YouTube (vídeo ou playlist) ou do Spotify (música, álbum ou playlist).</summary>
    public async Task<LinkContents> ReadLinkAsync(string link, Func<string?, Playlist?> playlistFor, CancellationToken ct = default)
    {
        link = link.Trim();
        if (SpotifyReader.IsSpotifyLink(link))
        {
            var spotify = await SpotifyReader.ReadAsync(link, ct);
            var name = spotify.Kind == "track" ? null : spotify.Name;
            var playlist = playlistFor(name);
            int batch = ++_batchCounter;
            var jobs = spotify.Tracks.Select((t, i) => new DownloadJob
            {
                Title = string.IsNullOrEmpty(t.Artist) ? t.Title : $"{t.Artist} — {t.Title}",
                KnownArtist = t.Artist,
                KnownTitle = t.Title,
                KnownDurationSeconds = t.DurationSeconds,
                Playlist = playlist,
                Batch = batch,
                SourceIndex = i,
            }).ToList();
            return new LinkContents(name, jobs);
        }

        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new InvalidOperationException("cole um link do YouTube ou do Spotify.");

        // Link de vídeo (inclusive dentro de uma playlist, watch?v=…&list=…): baixa só o vídeo.
        // Não precisa ler antes — o título aparece quando o download começa (economiza ~30 s).
        bool singleVideo = uri.Query.Contains("v=") || uri.Host.Contains("youtu.be") || uri.AbsolutePath.StartsWith("/shorts/");
        if (singleVideo)
            return new LinkContents(null, [new DownloadJob { Url = link, Title = link, Playlist = playlistFor(null) }]);

        var args = new List<string>
        {
            "--ignore-config", "--flat-playlist", "--encoding", "utf-8", "--js-runtimes", $"deno:{_tools.Deno}",
            "--print", "%(webpage_url,url)s\t%(title)s\t%(playlist_title|)s",
            link,
        };

        var result = await ProcessRunner.RunAsync(_tools.YtDlp, args, ct: ct);
        var entries = result.Output
            .Select(l => l.Split('\t'))
            .Where(p => p.Length >= 2 && p[0].StartsWith("http"))
            .ToList();
        if (entries.Count == 0)
            throw new InvalidOperationException(result.ExitCode != 0 ? result.ErrorMessage : "não encontrei nada para baixar nesse link.");

        string? collection = entries.Select(p => p.Length > 2 ? p[2] : "").FirstOrDefault(s => s.Length > 0);
        var target = playlistFor(collection);
        int batchId = ++_batchCounter;
        return new LinkContents(collection, entries.Select((p, i) => new DownloadJob
        {
            Url = p[0],
            Title = p[1],
            Playlist = target,
            Batch = batchId,
            SourceIndex = i,
        }).ToList());
    }

    #endregion

    #region Fila

    public void Enqueue(IEnumerable<DownloadJob> jobs)
    {
        foreach (var job in jobs) Jobs.Add(job);
        Pump();
    }

    public void Cancel(DownloadJob job)
    {
        if (job.State == DownloadState.Queued) job.State = DownloadState.Canceled;
        else job.Cancellation?.Cancel();
    }

    public void CancelAll()
    {
        foreach (var job in Jobs.Where(j => j.CanCancel).ToList()) Cancel(job);
    }

    public void Retry(DownloadJob job)
    {
        if (!job.CanRetry) return;
        job.Progress = 0;
        job.Detail = "";
        job.State = DownloadState.Queued;
        Pump();
    }

    public void ClearFinished()
    {
        foreach (var job in Jobs.Where(j => j.State is DownloadState.Done or DownloadState.Canceled).ToList())
            Jobs.Remove(job);
    }

    /// <summary>Começa os próximos da fila até o limite de downloads simultâneos (sempre na thread da interface).</summary>
    private void Pump()
    {
        while (_running < MaxParallel && Jobs.FirstOrDefault(j => j.State == DownloadState.Queued) is { } job)
        {
            _running++;
            // Muda o estado já aqui para o mesmo item não ser pego duas vezes.
            job.State = job.Url is null ? DownloadState.Searching : DownloadState.Downloading;
            _ = RunThenContinueAsync(job);
        }
    }

    private async Task RunThenContinueAsync(DownloadJob job)
    {
        try
        {
            await RunAsync(job);
        }
        finally
        {
            _running--;
            Pump();
        }
    }

    private async Task RunAsync(DownloadJob job)
    {
        using var cts = new CancellationTokenSource();
        job.Cancellation = cts;
        var work = Path.Combine(_tools.WorkDir, Guid.NewGuid().ToString("N")); // pasta temporária só deste download
        try
        {
            if (job.Url is null)
            {
                job.State = DownloadState.Searching;
                job.Url = await SearchAsync(job, cts.Token)
                          ?? throw new InvalidOperationException("não achei essa música no YouTube.");
            }

            job.State = DownloadState.Downloading;
            job.FilePath = await DownloadAsync(job, work, cts.Token);
            if (job.KnownTitle is not null) await Task.Run(() => WriteTags(job));
            job.Progress = 100;
            job.State = DownloadState.Done;
            await _completed(job);
        }
        catch (OperationCanceledException)
        {
            job.State = DownloadState.Canceled;
        }
        catch (Exception ex)
        {
            job.Detail = ex.Message;
            job.State = DownloadState.Failed;
        }
        finally
        {
            job.Cancellation = null;
            DeleteFolder(work);
        }
    }

    #endregion

    #region yt-dlp

    /// <summary>
    /// Procura a música do Spotify no YouTube Music (aba "Músicas": áudio oficial, sem clipe).
    /// Entre os 5 primeiros, prefere o de duração mais parecida com a do Spotify.
    /// </summary>
    private async Task<string?> SearchAsync(DownloadJob job, CancellationToken ct)
    {
        string query = $"{job.KnownArtist} {job.KnownTitle}".Trim();
        string[] sources =
        [
            $"https://music.youtube.com/search?q={Uri.EscapeDataString(query)}#songs",
            $"ytsearch5:{query}",
        ];

        foreach (var source in sources)
        {
            var result = await ProcessRunner.RunAsync(_tools.YtDlp,
            [
                "--ignore-config", "--flat-playlist", "--encoding", "utf-8", "--js-runtimes", $"deno:{_tools.Deno}",
                "--playlist-items", "1:5", "--print", "%(id)s\t%(duration|0)s", source,
            ], ct: ct);

            var candidates = result.Output
                .Select(l => l.Split('\t'))
                .Where(p => p.Length == 2 && p[0].Length == 11)
                .Select(p => (Id: p[0], Duration: double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0))
                .ToList();
            if (candidates.Count == 0) continue;

            var best = candidates[0];
            if (job.KnownDurationSeconds > 0)
            {
                var close = candidates
                    .Where(c => c.Duration > 0 && Math.Abs(c.Duration - job.KnownDurationSeconds) <= 15)
                    .OrderBy(c => Math.Abs(c.Duration - job.KnownDurationSeconds))
                    .ToList();
                if (close.Count > 0) best = close[0];
            }
            return $"https://www.youtube.com/watch?v={best.Id}";
        }
        return null;
    }

    private async Task<string> DownloadAsync(DownloadJob job, string workDir, CancellationToken ct)
    {
        string folder = _targetFolder(job);
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(workDir);

        // Nome do arquivo: "Artista - Título".
        bool known = job.KnownTitle is not null;
        string template = known
            ? SafeFileName(string.IsNullOrEmpty(job.KnownArtist) ? job.KnownTitle! : $"{job.KnownArtist} - {job.KnownTitle}").Replace("%", "%%") + ".%(ext)s"
            : "%(artist,creator,uploader)s - %(title)s.%(ext)s";

        // Vídeo do YouTube (sem dados do Spotify): limpa o título e separa "Artista - Música".
        // "Janji - Heroes Tonight (Official Video) | NCS Release" → artista "Janji", título "Heroes Tonight".
        string[] tidyTitle = known ? [] :
        [
            "--replace-in-metadata", "title", @"\s*[|｜].*$", "",
            "--replace-in-metadata", "title",
                @"(?i)\s*[\(\[][^\)\]]*(official|oficial|video|vídeo|clipe|lyric|letra|audio|áudio|visualizer|ncs release)[^\)\]]*[\)\]]", "",
            "--parse-metadata", @"title:(?P<artist>.+?)\s+[-–—]\s+(?P<title>.+)",
        ];

        var finalPathHolder = new string?[1]; // preenchido pela leitura da saída (outra thread)
        var result = await ProcessRunner.RunAsync(_tools.YtDlp,
        [
            .. tidyTitle,
            "--ignore-config", "--no-playlist", "--encoding", "utf-8", "--newline", "--progress",
            "--js-runtimes", $"deno:{_tools.Deno}",
            "--ffmpeg-location", _tools.FfmpegDir,
            "-f", "bestaudio/best", "-x", "--audio-format", "mp3", "--audio-quality", "0",
            "--embed-metadata", "--embed-thumbnail", "--convert-thumbnails", "jpg",
            // Capa quadrada: corta as bordas da miniatura 16:9 do YouTube.
            "--ppa", "ThumbnailsConvertor+FFmpeg_o:-c:v mjpeg -vf crop=\"'if(gt(ih,iw),iw,ih)':'if(gt(iw,ih),ih,iw)'\"",
            "--no-mtime", "--windows-filenames",
            "-P", folder, "-P", $"temp:{workDir}",
            "-o", template,
            "--progress-template", $"download:{ProgressPrefix}%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s",
            "--print", $"before_dl:{TitlePrefix}%(artist,creator,uploader)s — %(title)s",
            "--print", $"after_move:{FilePrefix}%(filepath)s",
            job.Url!,
        ], line => OnOutput(job, line, finalPathHolder), ct);

        if (result.ExitCode != 0) throw new InvalidOperationException(result.ErrorMessage);
        var finalPath = finalPathHolder[0] ?? result.Output.LastOrDefault(l => l.StartsWith(FilePrefix))?[FilePrefix.Length..];
        if (finalPath is null || !File.Exists(finalPath))
            throw new InvalidOperationException("o yt-dlp terminou mas o arquivo não apareceu.");
        return finalPath;
    }

    /// <summary>Chamado na thread de leitura da saída do yt-dlp.</summary>
    private void OnOutput(DownloadJob job, string line, string?[] finalPath)
    {
        if (line.StartsWith(FilePrefix))
        {
            finalPath[0] = line[FilePrefix.Length..].Trim();
            return;
        }
        if (line.StartsWith(TitlePrefix))
        {
            var title = line[TitlePrefix.Length..].Trim();
            if (job.KnownTitle is null) _dispatcher.BeginInvoke(() => job.Title = title);
            return;
        }
        if (!line.StartsWith(ProgressPrefix)) return;

        var parts = line[ProgressPrefix.Length..].Split('|');
        double.TryParse(parts[0].Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent);
        string speed = parts.Length > 1 ? parts[1].Trim() : "";
        string eta = parts.Length > 2 ? parts[2].Trim() : "";
        _dispatcher.BeginInvoke(() =>
        {
            if (job.State is not (DownloadState.Downloading or DownloadState.Converting)) return;
            job.Progress = percent;
            job.Detail = $"{percent:0}%" + (speed is "" or "Unknown B/s" or "NA" ? "" : $" · {speed}") +
                         (eta is "" or "Unknown" or "NA" ? "" : $" · faltam {eta}");
            if (percent >= 100) job.State = DownloadState.Converting;
        });
    }

    #endregion

    /// <summary>Grava título e artista do Spotify (mais confiáveis que os do vídeo).</summary>
    private static void WriteTags(DownloadJob job)
    {
        try
        {
            using var file = TagLib.File.Create(job.FilePath!);
            file.Tag.Title = job.KnownTitle;
            if (!string.IsNullOrWhiteSpace(job.KnownArtist))
                file.Tag.Performers = job.KnownArtist.Split(", ", StringSplitOptions.RemoveEmptyEntries);
            file.Save();
        }
        catch
        {
            // Sem tags do Spotify: fica com as do YouTube.
        }
    }

    private static void DeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch { }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length > 150 ? clean[..150] : clean;
    }
}
