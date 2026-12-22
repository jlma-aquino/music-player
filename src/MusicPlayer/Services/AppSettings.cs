using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MusicPlayer.Infrastructure;

namespace MusicPlayer.Services;

public enum RepeatMode { Off, All, One }

/// <summary>O que o app lembra entre uma execução e outra (%APPDATA%\MusicPlayer\settings.json).</summary>
public sealed class AppSettings
{
    public double Volume { get; set; } = 70;
    public bool Muted { get; set; }
    public bool Shuffle { get; set; }
    public RepeatMode Repeat { get; set; } = RepeatMode.Off;
    public List<string> Queue { get; set; } = [];
    public int CurrentIndex { get; set; } = -1;
    public double PositionSeconds { get; set; }
    /// <summary>Página aberta por último ("queue", "library", "folders" ou "playlist:&lt;id&gt;").</summary>
    public string Page { get; set; } = "queue";
    public bool EqEnabled { get; set; }
    public string EqPreset { get; set; } = "Plano";
    /// <summary>Barras do equalizador "Personalizado" (dB, 31 Hz → 16 kHz).</summary>
    public double[] EqCustomGains { get; set; } = [];
    /// <summary>Pasta das músicas baixadas (vazio = Música\musics).</summary>
    public string DownloadFolder { get; set; } = "";
    /// <summary>As músicas já baixadas foram separadas em pastas por playlist (acontece uma vez só).</summary>
    public bool FoldersOrganized { get; set; }
    public DateTime LastUpdateCheckUtc { get; set; }
    /// <summary>Versão para a qual a pessoa escolheu "Depois": não avisa de novo sozinho.</summary>
    public string DismissedVersion { get; set; } = "";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string FilePath { get; } = AppPaths.DataFile("settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch { }
        return new();
    }

    public void Save()
    {
        try
        {
            AppPaths.WriteAllTextAtomic(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch { }
    }
}
