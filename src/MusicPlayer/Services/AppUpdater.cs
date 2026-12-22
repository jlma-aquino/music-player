using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace MusicPlayer.Services;

/// <summary>Uma versão do app de PC publicada no GitHub Releases.</summary>
public sealed record AppRelease(Version Version, string Notes, string ZipUrl, long ZipSize, string Sha256);

/// <summary>
/// Atualização do próprio app pelo GitHub Releases.
/// As versões do PC saem com a tag "pc-v1.2.3" e um .zip; as do celular ("v1.2.3", .apk) são ignoradas.
///
/// Um programa aberto não pode trocar os próprios arquivos. Então a versão nova é extraída numa pasta
/// temporária e aberta com "--apply-update": ela espera este app fechar, copia os arquivos e o abre de novo.
/// </summary>
public static class AppUpdater
{
    private const string ReleasesUrl = "https://api.github.com/repos/jlma-aquino/music-player/releases?per_page=50";
    private const string DownloadPrefix = "https://github.com/jlma-aquino/music-player/releases/download/";
    private const string TagPrefix = "pc-v";
    private const string ExeName = "MusicPlayer.exe";
    public const string ApplyArgument = "--apply-update";

    private static readonly HttpClient Http = CreateHttp();

    private static string WorkDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MusicPlayer", "update");

    public static Version CurrentVersion { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));

    /// <summary>A versão de PC mais nova publicada, ou nulo se não houver nenhuma.</summary>
    public static async Task<AppRelease?> FetchLatestAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        return ParseLatest(await Http.GetStringAsync(ReleasesUrl, timeout.Token));
    }

    public static AppRelease? ParseLatest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        AppRelease? best = null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
            var tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!tag.StartsWith(TagPrefix) || !Version.TryParse(tag[TagPrefix.Length..], out var version)) continue;
            version = Normalize(version);
            if (best is not null && version <= best.Version) continue;

            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                var url = a.GetProperty("browser_download_url").GetString() ?? "";
                if (!url.StartsWith(DownloadPrefix) || !url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                var digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                if (!digest.StartsWith("sha256:")) continue; // sem o SHA-256 não dá para conferir o download
                best = new AppRelease(version, r.GetProperty("body").GetString()?.Trim() ?? "", url,
                    a.GetProperty("size").GetInt64(), digest["sha256:".Length..]);
                break;
            }
        }
        return best;
    }

    /// <summary>Baixa, confere e extrai. Devolve o executável da versão nova.</summary>
    public static async Task<string> DownloadAsync(AppRelease release, IProgress<double> progress, CancellationToken ct = default)
    {
        await Task.Run(() => EnsureWritable(AppContext.BaseDirectory), ct);
        DeleteFolder(WorkDir);
        Directory.CreateDirectory(WorkDir);
        var zip = Path.Combine(WorkDir, "update.zip");

        string actual;
        using (var response = await Http.GetAsync(release.ZipUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var target = File.Create(zip);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long done = 0;
            int read;
            var tick = Stopwatch.StartNew();
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                sha.AppendData(buffer, 0, read);
                done += read;
                if (tick.ElapsedMilliseconds < 200) continue;
                progress.Report(100.0 * done / Math.Max(1, release.ZipSize));
                tick.Restart();
            }
            actual = Convert.ToHexString(sha.GetHashAndReset());
        }
        if (!actual.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            DeleteFolder(WorkDir);
            throw new InvalidOperationException("o arquivo baixado não confere com o publicado e foi descartado.");
        }

        progress.Report(100);
        var files = Path.Combine(WorkDir, "files");
        await Task.Run(() => ZipFile.ExtractToDirectory(zip, files), ct);
        File.Delete(zip);
        return Directory.EnumerateFiles(files, ExeName, SearchOption.AllDirectories).FirstOrDefault()
               ?? throw new InvalidOperationException("o pacote não tem o " + ExeName + ".");
    }

    /// <summary>Abre a versão nova no modo de instalação. Quem chama deve fechar o app em seguida.</summary>
    public static void StartApply(string newExe)
    {
        var info = new ProcessStartInfo(newExe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(newExe)! };
        info.ArgumentList.Add(ApplyArgument);
        info.ArgumentList.Add(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        Process.Start(info);
    }

    /// <summary>Roda na versão nova: espera o app antigo fechar, troca os arquivos e abre o app atualizado.</summary>
    public static void Apply(string targetDir, int oldProcessId)
    {
        try
        {
            using var old = Process.GetProcessById(oldProcessId);
            if (!old.WaitForExit(60_000)) throw new InvalidOperationException("o Music Player não fechou.");
        }
        catch (ArgumentException)
        {
            // Já fechou.
        }

        if (!File.Exists(Path.Combine(targetDir, ExeName))) throw new InvalidOperationException("pasta do app não encontrada.");
        ReplaceFiles(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), targetDir);
        Process.Start(new ProcessStartInfo(Path.Combine(targetDir, ExeName)) { UseShellExecute = true, WorkingDirectory = targetDir });
    }

    /// <summary>Troca os arquivos guardando os antigos; se algo falhar no meio, devolve tudo como estava.</summary>
    private static void ReplaceFiles(string source, string target)
    {
        var backup = Path.Combine(target, ".old-version");
        DeleteFolder(backup);
        var replaced = new List<(string Current, string? Saved)>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var current = Path.Combine(target, relative);
                var saved = Path.Combine(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                if (File.Exists(current))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    Retry(() => File.Move(current, saved));
                    replaced.Add((current, saved));
                }
                else
                {
                    replaced.Add((current, null));
                }
                Retry(() => File.Copy(file, current, overwrite: true));
            }
        }
        catch
        {
            foreach (var (current, saved) in replaced)
            {
                try
                {
                    if (saved is not null) File.Move(saved, current, overwrite: true);
                    else File.Delete(current);
                }
                catch { }
            }
            throw;
        }
        DeleteFolder(backup);
    }

    /// <summary>O antivírus pode segurar um arquivo por um instante.</summary>
    private static void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (attempt < 10 && (ex is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(500);
            }
        }
    }

    /// <summary>Apaga o que sobrou da última atualização.</summary>
    public static void Cleanup() => DeleteFolder(WorkDir);

    private static void EnsureWritable(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
        }
        catch
        {
            throw new InvalidOperationException("sem permissão para gravar na pasta do app. Mova a pasta do Music Player para outro lugar (ex.: Documentos).");
        }
    }

    private static void DeleteFolder(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch { }
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MusicPlayer-Windows");
        return http;
    }
}