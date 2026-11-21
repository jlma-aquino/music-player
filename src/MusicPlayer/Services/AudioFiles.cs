using System.IO;
using MusicPlayer.Models;

namespace MusicPlayer.Services;

public static class AudioFiles
{
    private static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
    };

    /// <summary>Arquivos de áudio de uma pasta e subpastas, em ordem de caminho.</summary>
    public static List<string> Enumerate(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*", Recursive)
                .Where(Track.IsSupported)
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Transforma uma mistura de arquivos e pastas em uma lista de arquivos de áudio.</summary>
    public static List<string> Expand(IEnumerable<string> paths)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path)) result.AddRange(Enumerate(path));
            else if (Track.IsSupported(path) && File.Exists(path)) result.Add(Path.GetFullPath(path));
        }
        return result;
    }
}
