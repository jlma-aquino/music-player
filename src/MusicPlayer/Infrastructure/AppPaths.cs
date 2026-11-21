using System.IO;

namespace MusicPlayer.Infrastructure;

public static class AppPaths
{
    /// <summary>%APPDATA%\MusicPlayer — configurações, cache da biblioteca e playlists.</summary>
    public static string DataFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicPlayer");

    public static string DataFile(string name) => Path.Combine(DataFolder, name);

    /// <summary>Grava num arquivo temporário e troca no fim, para não corromper se o app fechar no meio.</summary>
    public static void WriteAllTextAtomic(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
