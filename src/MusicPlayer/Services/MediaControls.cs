using MusicPlayer.Models;
using WinMedia = global::Windows.Media;
using WinPlayback = global::Windows.Media.Playback;
using WinStreams = global::Windows.Storage.Streams;

namespace MusicPlayer.Services;

public enum MediaButton { Play, Pause, Next, Previous, Stop }

/// <summary>
/// Liga o app ao painel de mídia do Windows (o que aparece ao mudar o volume)
/// e às teclas de mídia do teclado, via SystemMediaTransportControls.
/// </summary>
public sealed class MediaControls : IDisposable
{
    // Um MediaPlayer do WinRT é usado só para obter os controles de mídia
    // de um app desktop; o áudio em si é tocado pelo NAudio.
    private readonly WinPlayback.MediaPlayer _host;
    private readonly WinMedia.SystemMediaTransportControls _smtc;

    /// <summary>Disparado numa thread de fundo.</summary>
    public event Action<MediaButton>? ButtonPressed;

    public MediaControls()
    {
        _host = new WinPlayback.MediaPlayer();
        _host.CommandManager.IsEnabled = false;
        _smtc = _host.SystemMediaTransportControls;
        _smtc.IsEnabled = true;
        _smtc.IsPlayEnabled = true;
        _smtc.IsPauseEnabled = true;
        _smtc.IsNextEnabled = true;
        _smtc.IsPreviousEnabled = true;
        _smtc.IsStopEnabled = true;
        _smtc.PlaybackStatus = WinMedia.MediaPlaybackStatus.Closed;
        _smtc.ButtonPressed += OnButtonPressed;
    }

    public void SetPlaying(bool? playing) =>
        _smtc.PlaybackStatus = playing switch
        {
            true => WinMedia.MediaPlaybackStatus.Playing,
            false => WinMedia.MediaPlaybackStatus.Paused,
            null => WinMedia.MediaPlaybackStatus.Closed,
        };

    public async Task UpdateTrackAsync(Track? track, byte[]? cover)
    {
        var display = _smtc.DisplayUpdater;
        display.ClearAll();
        if (track is not null)
        {
            display.Type = WinMedia.MediaPlaybackType.Music;
            display.MusicProperties.Title = track.Title;
            display.MusicProperties.Artist = track.Artist;
            display.MusicProperties.AlbumTitle = track.Album;
            if (cover is { Length: > 0 })
            {
                var stream = new WinStreams.InMemoryRandomAccessStream();
                using (var writer = new WinStreams.DataWriter(stream))
                {
                    writer.WriteBytes(cover);
                    await writer.StoreAsync();
                    writer.DetachStream();
                }
                stream.Seek(0);
                display.Thumbnail = WinStreams.RandomAccessStreamReference.CreateFromStream(stream);
            }
        }
        display.Update();
    }

    public void Dispose()
    {
        _smtc.ButtonPressed -= OnButtonPressed;
        _smtc.DisplayUpdater.ClearAll();
        _smtc.DisplayUpdater.Update();
        _host.Dispose();
    }

    private void OnButtonPressed(WinMedia.SystemMediaTransportControls sender,
        WinMedia.SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        MediaButton? button = args.Button switch
        {
            WinMedia.SystemMediaTransportControlsButton.Play => MediaButton.Play,
            WinMedia.SystemMediaTransportControlsButton.Pause => MediaButton.Pause,
            WinMedia.SystemMediaTransportControlsButton.Next => MediaButton.Next,
            WinMedia.SystemMediaTransportControlsButton.Previous => MediaButton.Previous,
            WinMedia.SystemMediaTransportControlsButton.Stop => MediaButton.Stop,
            _ => null,
        };
        if (button is { } b) ButtonPressed?.Invoke(b);
    }
}
