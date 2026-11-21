using System.IO;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace MusicPlayer.Services;

/// <summary>
/// Toca um arquivo por vez com NAudio. A cadeia de áudio é:
/// leitor do arquivo → equalizador → volume → saída.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    /// <summary>Ajustes do equalizador; valem para todas as músicas.</summary>
    public Equalizer Equalizer { get; } = new();

    private WaveOutEvent? _output;
    private WaveStream? _reader;
    private VolumeSampleProvider? _volumeStage;
    private float _volume = 0.7f;

    /// <summary>A música chegou ao fim sozinha (não por pausa ou troca).</summary>
    public event EventHandler? TrackEnded;
    public event EventHandler<Exception>? PlaybackError;

    public bool IsLoaded => _reader is not null;
    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;
    public TimeSpan CurrentTime => _reader?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan TotalTime => _reader?.TotalTime ?? TimeSpan.Zero;

    /// <summary>Volume linear de 0 a 1.</summary>
    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (_volumeStage is not null) _volumeStage.Volume = _volume;
        }
    }

    public void Load(string path)
    {
        Close();
        var reader = OpenReader(path);
        try
        {
            var equalized = new EqualizerSampleProvider((ISampleProvider)reader, Equalizer);
            _volumeStage = new VolumeSampleProvider(equalized) { Volume = _volume };
            _output = new WaveOutEvent { DesiredLatency = 200 };
            _output.PlaybackStopped += OnPlaybackStopped;
            _output.Init(_volumeStage);
            _reader = reader;
        }
        catch
        {
            reader.Dispose();
            Close();
            throw;
        }
    }

    public void Play() => _output?.Play();
    public void Pause() => _output?.Pause();

    public void Seek(TimeSpan position)
    {
        if (_reader is null) return;
        var max = _reader.TotalTime - TimeSpan.FromMilliseconds(50);
        _reader.CurrentTime = position < TimeSpan.Zero ? TimeSpan.Zero : position > max ? max : position;
    }

    public void Close()
    {
        if (_output is not null)
        {
            // Desinscreve antes de parar, senão a parada seria lida como "fim da música".
            _output.PlaybackStopped -= OnPlaybackStopped;
            _output.Stop();
            _output.Dispose();
            _output = null;
        }
        _reader?.Dispose();
        _reader = null;
        _volumeStage = null;
    }

    public void Dispose() => Close();

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null) PlaybackError?.Invoke(this, e.Exception);
        else TrackEnded?.Invoke(this, EventArgs.Empty);
    }

    private static WaveStream OpenReader(string path) =>
        Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase)
            ? new VorbisWaveReader(path)
            // MP3/WAV nativos; FLAC e M4A via Media Foundation do Windows.
            : new AudioFileReader(path);
}
