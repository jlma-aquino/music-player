using System.Windows;
using MusicPlayer.Models;
using MusicPlayer.Services;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Views;

/// <summary>Músicas sendo arrastadas dentro do app (e de qual página vieram).</summary>
public sealed record TrackDragData(IReadOnlyList<Track> Tracks, TrackPageViewModel? Source)
{
    public const string Format = "MusicPlayer.Tracks";

    public static bool HasTracksOrFiles(IDataObject data) =>
        data.GetDataPresent(Format) || data.GetDataPresent(DataFormats.FileDrop);

    /// <summary>Músicas arrastadas do app, ou arquivos/pastas arrastados do Explorador.</summary>
    public static async Task<IReadOnlyList<Track>> GetTracksAsync(IDataObject data)
    {
        if (data.GetData(Format) is TrackDragData drag) return drag.Tracks;
        if (data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            var files = await Task.Run(() => AudioFiles.Expand(paths));
            return await TrackCache.ResolveAsync(files);
        }
        return [];
    }
}
