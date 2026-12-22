using System.IO;
using System.Text.RegularExpressions;
using MusicPlayer.Models;

namespace MusicPlayer.Services;

/// <summary>
/// Pastas das músicas baixadas, uma por playlist (igual ao app do celular):
///   Música\musics\            → baixadas "só para a biblioteca"
///   Música\musics\[playlist]\ → baixadas para uma playlist (ou adicionadas a ela depois)
/// Só mexe em arquivos que o próprio app baixou; as outras músicas ficam onde estão.
/// </summary>
public static partial class MusicFolders
{
    /// <summary>Nome de pasta válido no Windows: sem \ / : * ? " &lt; &gt; |, sem pontos/espaços nas pontas, até 80 caracteres.</summary>
    public static string SafeName(string name)
    {
        var clean = Spaces().Replace(Invalid().Replace(name, " "), " ").Trim(' ', '.');
        if (clean.Length > 80)
        {
            // Não corta um emoji (dois caracteres) ao meio.
            int cut = char.IsHighSurrogate(clean[79]) ? 79 : 80;
            clean = clean[..cut].Trim(' ', '.');
        }
        return Reserved().IsMatch(clean) ? "_" + clean : clean;
    }

    public static string For(string root, string? playlistName)
    {
        var folder = playlistName is null ? "" : SafeName(playlistName);
        return folder.Length == 0 ? root : Path.Combine(root, folder);
    }

    /// <summary>O arquivo está direto nesta pasta (não numa subpasta).</summary>
    public static bool IsDirectlyIn(string file, string folder) => SameFolder(Path.GetDirectoryName(file) ?? "", folder);

    public static bool SameFolder(string a, string b) =>
        Path.TrimEndingDirectorySeparator(a).Equals(Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>Os MP3 baixados pelo app guardam o link do YouTube nas tags (campo "purl", gravado pelo yt-dlp).</summary>
    public static bool IsDownloadedByApp(string path)
    {
        if (!Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var file = TagLib.File.Create(path);
            return file.GetTag(TagLib.TagTypes.Id3v2) is TagLib.Id3v2.Tag tag &&
                   tag.GetFrames<TagLib.Id3v2.UserTextInformationFrame>().Any(f =>
                       f.Description.Equals("purl", StringComparison.OrdinalIgnoreCase) &&
                       f.Text.Any(t => t.Contains("youtube.com/", StringComparison.OrdinalIgnoreCase)));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Move para a pasta sem substituir nada (nome repetido ganha " (1)"). Nulo se não deu ou se já está lá.</summary>
    public static string? TryMove(string file, string folder)
    {
        try
        {
            if (!File.Exists(file) || IsDirectlyIn(file, folder)) return null;
            Directory.CreateDirectory(folder);
            var name = Path.GetFileNameWithoutExtension(file);
            var ext = Path.GetExtension(file);
            var target = Path.Combine(folder, name + ext);
            for (int i = 1; File.Exists(target); i++) target = Path.Combine(folder, $"{name} ({i}){ext}");
            File.Move(file, target);
            return target;
        }
        catch
        {
            return null; // em uso, sem permissão…: a música continua funcionando de onde está
        }
    }

    /// <summary>Os arquivos desta pasta (sem subpastas) que o app baixou.</summary>
    public static List<string> DownloadedIn(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder).Where(Track.IsSupported).Where(IsDownloadedByApp).ToList()
                : [];
        }
        catch
        {
            return [];
        }
    }

    public static void DeleteIfEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch { }
    }

    [GeneratedRegex(@"[\\/:*?""<>|\p{Cc}]")]
    private static partial Regex Invalid();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Nomes que o Windows não aceita como pasta (CON, NUL, COM1…).</summary>
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
}