using NAudio.Dsp;
using NAudio.Wave;

namespace MusicPlayer.Services;

/// <summary>
/// Ajustes do equalizador de 10 bandas. Pode ser alterado pela interface a qualquer momento;
/// o áudio (outra thread) pega os valores novos no próximo bloco de amostras.
/// </summary>
public sealed class Equalizer
{
    /// <summary>Frequências centrais (Hz), uma oitava de distância entre elas.</summary>
    public static readonly float[] Frequencies = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    public const float MinGainDb = -12, MaxGainDb = 12;

    private readonly float[] _gains = new float[Frequencies.Length];
    private volatile bool _enabled;
    private int _version;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            Interlocked.Increment(ref _version);
        }
    }

    public float GetGain(int band) => _gains[band];

    public void SetGain(int band, float db)
    {
        _gains[band] = Math.Clamp(db, MinGainDb, MaxGainDb);
        Interlocked.Increment(ref _version);
    }

    public void SetGains(IReadOnlyList<double> dbs)
    {
        for (int i = 0; i < _gains.Length && i < dbs.Count; i++)
            _gains[i] = (float)Math.Clamp(dbs[i], MinGainDb, MaxGainDb);
        Interlocked.Increment(ref _version);
    }

    internal int Version => Volatile.Read(ref _version);

    internal float[] SnapshotGains() => (float[])_gains.Clone();
}

/// <summary>
/// Aplica o equalizador: 10 filtros "peaking" (biquad) por canal.
/// Com o equalizador desligado ou todo em 0 dB, o áudio passa direto, sem custo.
/// </summary>
public sealed class EqualizerSampleProvider : ISampleProvider
{
    // Q ≈ 1,4 dá bandas de uma oitava, que se encaixam sem buracos nem picos.
    private const float Q = 1.41f;

    private readonly ISampleProvider _source;
    private readonly Equalizer _settings;
    private readonly int _channels;
    private readonly float _sampleRate;
    private readonly BiQuadFilter?[,] _filters;
    private int _appliedVersion = -1;
    private bool _active;
    private float _preamp = 1f;

    public EqualizerSampleProvider(ISampleProvider source, Equalizer settings)
    {
        _source = source;
        _settings = settings;
        _channels = source.WaveFormat.Channels;
        _sampleRate = source.WaveFormat.SampleRate;
        _filters = new BiQuadFilter?[_channels, Equalizer.Frequencies.Length];
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        int read = _source.Read(buffer, offset, count);
        if (_settings.Version != _appliedVersion) Update();
        if (!_active) return read;

        int bands = Equalizer.Frequencies.Length;
        for (int i = 0; i < read; i++)
        {
            int ch = i % _channels;
            float sample = buffer[offset + i] * _preamp;
            for (int b = 0; b < bands; b++)
            {
                var filter = _filters[ch, b];
                if (filter is not null) sample = filter.Transform(sample);
            }
            buffer[offset + i] = SoftClip(sample);
        }
        return read;
    }

    private void Update()
    {
        _appliedVersion = _settings.Version;
        var gains = _settings.SnapshotGains();
        bool wasActive = _active;
        _active = _settings.Enabled && gains.Any(g => Math.Abs(g) > 0.01f);
        if (!_active) return;
        if (!wasActive) Array.Clear(_filters); // estado antigo dos filtros causaria um estalo ao religar

        // Reserva de volume: reforçar graves em +6 dB pode estourar o sinal.
        // Abaixa o todo pela metade do maior reforço; o SoftClip cuida do resto.
        float maxBoost = Math.Max(0, gains.Max());
        _preamp = DbToLinear(-maxBoost * 0.5f);

        for (int b = 0; b < gains.Length; b++)
        {
            float freq = Equalizer.Frequencies[b];
            bool usable = freq < _sampleRate * 0.45f && Math.Abs(gains[b]) > 0.01f;
            for (int ch = 0; ch < _channels; ch++)
            {
                if (!usable)
                {
                    _filters[ch, b] = null;
                }
                else if (_filters[ch, b] is { } existing)
                {
                    // Mantém o estado interno do filtro: evita estalos ao mexer na barra.
                    existing.SetPeakingEq(_sampleRate, freq, Q, gains[b]);
                }
                else
                {
                    _filters[ch, b] = BiQuadFilter.PeakingEQ(_sampleRate, freq, Q, gains[b]);
                }
            }
        }
    }

    private static float DbToLinear(float db) => MathF.Pow(10, db / 20);

    /// <summary>Limita picos acima de ±0,9 de forma suave em vez de cortar seco (distorção menos audível).</summary>
    private static float SoftClip(float x)
    {
        const float knee = 0.9f;
        float abs = MathF.Abs(x);
        if (abs <= knee) return x;
        float over = (abs - knee) / (1 - knee);
        return MathF.Sign(x) * (knee + (1 - knee) * MathF.Tanh(over));
    }
}
