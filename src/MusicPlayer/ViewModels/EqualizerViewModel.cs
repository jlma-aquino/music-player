using System.Windows.Input;
using MusicPlayer.Infrastructure;
using MusicPlayer.Services;

namespace MusicPlayer.ViewModels;

public sealed record EqPreset(string Name, double[] Gains)
{
    public const string CustomName = "Personalizado";
    public override string ToString() => Name;
}

public sealed class EqBand : ObservableObject
{
    private readonly Action<EqBand> _changed;

    public EqBand(int index, Action<EqBand> changed)
    {
        Index = index;
        _changed = changed;
        float f = Equalizer.Frequencies[index];
        Label = f >= 1000 ? $"{f / 1000:0}k" : $"{f:0}";
    }

    public int Index { get; }
    /// <summary>Frequência curta para a tela: 31, 62 … 1k … 16k.</summary>
    public string Label { get; }

    private double _gain;
    public double Gain
    {
        get => _gain;
        set
        {
            value = Math.Round(Math.Clamp(value, Equalizer.MinGainDb, Equalizer.MaxGainDb) * 2) / 2; // passos de 0,5 dB
            if (!Set(ref _gain, value)) return;
            OnPropertyChanged(nameof(GainText));
            _changed(this);
        }
    }

    public string GainText => Gain switch
    {
        0 => "0",
        > 0 => $"+{Gain:0.#}",
        _ => $"{Gain:0.#}",
    };

    /// <summary>Muda o valor sem avisar (usado ao aplicar uma predefinição inteira).</summary>
    internal void SetSilently(double gain)
    {
        _gain = gain;
        OnPropertyChanged(nameof(Gain));
        OnPropertyChanged(nameof(GainText));
    }
}

public sealed class EqualizerViewModel : ObservableObject
{
    private readonly Equalizer _eq;
    private readonly EqPreset _custom = new(EqPreset.CustomName, new double[Equalizer.Frequencies.Length]);

    public EqualizerViewModel(Equalizer eq)
    {
        _eq = eq;
        Bands = Enumerable.Range(0, Equalizer.Frequencies.Length).Select(i => new EqBand(i, OnBandChanged)).ToList();
        Presets = [.. BuiltInPresets, _custom];
        _selectedPreset = Presets[0];
        ResetCommand = new RelayCommand(() => SelectedPreset = Presets[0]);
    }

    //                                31  62 125 250 500  1k  2k  4k  8k 16k
    private static readonly EqPreset[] BuiltInPresets =
    [
        new("Plano",          [ 0,  0,  0,  0,  0,  0,  0,  0,  0,  0]),
        new("Grave+",         [ 6,  5,  4,  2,  0,  0,  0,  0,  0,  0]),
        new("Grave forte",    [ 9,  8,  6,  3,  0, -1,  0,  0,  0,  0]),
        new("Rock",           [ 5,  4,  3,  1, -1, -1,  1,  3,  4,  5]),
        new("Pop",            [-1,  0,  2,  4,  5,  4,  2,  0, -1, -1]),
        new("Eletrônica",     [ 5,  4,  1,  0, -2,  2,  1,  1,  4,  5]),
        new("Hip-hop / Funk", [ 5,  4,  1,  3, -1, -1,  1, -1,  2,  3]),
        new("Vocal",          [-2, -3, -3,  1,  4,  4,  3,  1,  0, -2]),
        new("Acústico",       [ 4,  4,  3,  1,  2,  2,  3,  3,  3,  2]),
        new("Clássica",       [ 4,  3,  3,  2, -1, -1,  0,  2,  3,  4]),
        new("Agudos+",        [ 0,  0,  0,  0,  0,  1,  3,  5,  6,  7]),
        new("Menos grave",    [-6, -5, -4, -2,  0,  0,  0,  0,  0,  0]),
    ];

    public IReadOnlyList<EqBand> Bands { get; }
    public IReadOnlyList<EqPreset> Presets { get; }
    public ICommand ResetCommand { get; }

    private bool _isEnabled;
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!Set(ref _isEnabled, value)) return;
            _eq.Enabled = value;
            OnPropertyChanged(nameof(IsActive));
        }
    }

    /// <summary>Ligado e com alguma banda fora do zero (ícone da barra fica colorido).</summary>
    public bool IsActive => IsEnabled && Bands.Any(b => b.Gain != 0);

    private EqPreset _selectedPreset;
    public EqPreset SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || !Set(ref _selectedPreset, value)) return;
            ApplyGains(value.Gains);
            if (value != Presets[0]) IsEnabled = true; // escolher um som já liga o equalizador
        }
    }

    private void ApplyGains(IReadOnlyList<double> gains)
    {
        for (int i = 0; i < Bands.Count; i++) Bands[i].SetSilently(gains[i]);
        _eq.SetGains(gains);
        OnPropertyChanged(nameof(IsActive));
    }

    /// <summary>Mexer numa barra vira "Personalizado" e liga o equalizador.</summary>
    private void OnBandChanged(EqBand band)
    {
        _eq.SetGain(band.Index, (float)band.Gain);
        for (int i = 0; i < Bands.Count; i++) _custom.Gains[i] = Bands[i].Gain;
        if (_selectedPreset != _custom)
        {
            _selectedPreset = _custom;
            OnPropertyChanged(nameof(SelectedPreset));
        }
        IsEnabled = true;
        OnPropertyChanged(nameof(IsActive));
    }

    public void Restore(bool enabled, string? presetName, double[]? gains)
    {
        if (gains is { Length: > 0 })
            for (int i = 0; i < _custom.Gains.Length && i < gains.Length; i++) _custom.Gains[i] = gains[i];

        var preset = Presets.FirstOrDefault(p => p.Name == presetName) ?? _custom;
        _selectedPreset = preset;
        OnPropertyChanged(nameof(SelectedPreset));
        ApplyGains(preset.Gains);
        IsEnabled = enabled;
    }

    /// <summary>Guarda a predefinição escolhida e as barras do "Personalizado" (para não perdê-las ao testar outra).</summary>
    public (bool Enabled, string Preset, double[] CustomGains) Snapshot() =>
        (IsEnabled, SelectedPreset.Name, (double[])_custom.Gains.Clone());
}
