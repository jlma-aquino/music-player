using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using MusicPlayer.Infrastructure;
using MusicPlayer.Models;

namespace MusicPlayer.Services;

/// <summary>Playlists salvas em %APPDATA%\MusicPlayer\playlists.json (guardam o caminho de cada música).</summary>
public sealed class PlaylistStore
{
    private static readonly string FilePath = AppPaths.DataFile("playlists.json");
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private bool _savePending;

    public ObservableCollection<Playlist> Playlists { get; } = [];

    public async Task LoadAsync()
    {
        List<PlaylistData>? data = null;
        try
        {
            if (File.Exists(FilePath))
                data = JsonSerializer.Deserialize<List<PlaylistData>>(File.ReadAllText(FilePath));
        }
        catch { }
        if (data is null) return;

        await TrackCache.ResolveAsync(data.SelectMany(d => d.Paths));
        foreach (var d in data)
        {
            var playlist = new Playlist(d.Id, d.Name);
            foreach (var path in d.Paths.Distinct(StringComparer.OrdinalIgnoreCase))
                if (TrackCache.Find(path) is { } track) playlist.Tracks.Add(track);
            Watch(playlist);
            Playlists.Add(playlist);
        }
    }

    public Playlist Create(string name, IEnumerable<Track>? tracks = null)
    {
        var playlist = new Playlist(Guid.NewGuid().ToString("N"), name);
        foreach (var t in (tracks ?? []).Distinct()) playlist.Tracks.Add(t);
        Watch(playlist);
        Playlists.Add(playlist);
        ScheduleSave();
        return playlist;
    }

    public void Delete(Playlist playlist)
    {
        Playlists.Remove(playlist);
        ScheduleSave();
    }

    public string UniqueName(string baseName)
    {
        if (!Playlists.Any(p => p.Name.Equals(baseName, StringComparison.CurrentCultureIgnoreCase))) return baseName;
        for (int i = 2; ; i++)
        {
            var name = $"{baseName} {i}";
            if (!Playlists.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) return name;
        }
    }

    public void Save()
    {
        _savePending = false;
        try
        {
            var data = Playlists.Select(p => new PlaylistData
            {
                Id = p.Id,
                Name = p.Name,
                Paths = p.Tracks.Select(t => t.FilePath).ToList(),
            }).ToList();
            AppPaths.WriteAllTextAtomic(FilePath, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    /// <summary>Junta várias mudanças seguidas (ex.: arrastar 50 músicas) em uma gravação só.</summary>
    private void ScheduleSave()
    {
        if (_savePending) return;
        _savePending = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (_savePending) Save(); });
    }

    private void Watch(Playlist playlist)
    {
        playlist.Tracks.CollectionChanged += (_, _) => ScheduleSave();
        playlist.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Playlist.Name)) ScheduleSave();
        };
    }

    private sealed class PlaylistData
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public List<string> Paths { get; set; } = [];
    }
}
