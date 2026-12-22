using System.IO;
using MusicPlayer.Infrastructure;

namespace MusicPlayer.Models;

/// <summary>Metadados lidos de um arquivo de áudio (imutável; vai para o cache da biblioteca).</summary>
public sealed record TrackInfo(string Title, string Artist, string Album, TimeSpan Duration, long Size, DateTime ModifiedUtc)
{
    /// <summary>Lê as tags do arquivo. Nunca lança: se as tags falharem, usa o nome do arquivo.</summary>
    public static TrackInfo Read(string path)
    {
        string title = Path.GetFileNameWithoutExtension(path);
        string artist = "", album = "";
        TimeSpan duration = TimeSpan.Zero;
        long size = 0;
        DateTime modified = default;

        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists)
            {
                size = fi.Length;
                modified = fi.LastWriteTimeUtc;
            }
        }
        catch { }

        try
        {
            using var file = TagLib.File.Create(path);
            var tag = file.Tag;
            if (!string.IsNullOrWhiteSpace(tag.Title)) title = tag.Title.Trim();
            artist = FirstNonEmpty(tag.JoinedPerformers, tag.JoinedAlbumArtists);
            album = tag.Album?.Trim() ?? "";
            duration = file.Properties?.Duration ?? TimeSpan.Zero;
        }
        catch
        {
            // Sem tags, tags corrompidas ou arquivo ainda sendo gravado: fica com o nome do arquivo.
        }

        return new TrackInfo(title, artist, album, duration, size, modified);
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
}

/// <summary>
/// Uma música. Existe um único objeto por arquivo (ver TrackCache), compartilhado entre
/// biblioteca, fila e playlists — assim o destaque de "tocando agora" aparece em todas.
/// </summary>
public sealed class Track : ObservableObject
{
    public static readonly string[] SupportedExtensions = [".mp3", ".flac", ".m4a", ".wav", ".ogg"];

    public Track(string filePath, TrackInfo info)
    {
        FilePath = filePath;
        Apply(info);
    }

    /// <summary>Caminho atual. Só muda por TrackCache.Move, quando o app organiza o arquivo em outra pasta.</summary>
    public string FilePath { get; internal set; }

    private string _title = "";
    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    private string _artist = "";
    public string Artist
    {
        get => _artist;
        private set
        {
            if (Set(ref _artist, value)) OnPropertyChanged(nameof(ArtistDisplay));
        }
    }

    private string _album = "";
    public string Album
    {
        get => _album;
        private set => Set(ref _album, value);
    }

    private TimeSpan _duration;
    public TimeSpan Duration
    {
        get => _duration;
        private set
        {
            if (Set(ref _duration, value)) OnPropertyChanged(nameof(DurationText));
        }
    }

    public long FileSize { get; private set; }
    public DateTime ModifiedUtc { get; private set; }

    public string DurationText => Duration > TimeSpan.Zero ? TimeFormat.Format(Duration) : "";
    public string ArtistDisplay => string.IsNullOrWhiteSpace(Artist) ? "Artista desconhecido" : Artist;

    private bool _isCurrent;
    /// <summary>Verdadeiro para a música carregada no player (destaque nas listas).</summary>
    public bool IsCurrent
    {
        get => _isCurrent;
        set => Set(ref _isCurrent, value);
    }

    public void Apply(TrackInfo info)
    {
        Title = info.Title;
        Artist = info.Artist;
        Album = info.Album;
        Duration = info.Duration;
        FileSize = info.Size;
        ModifiedUtc = info.ModifiedUtc;
    }

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}
