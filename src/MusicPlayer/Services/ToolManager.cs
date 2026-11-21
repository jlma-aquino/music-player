using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MusicPlayer.Infrastructure;

namespace MusicPlayer.Services;

/// <summary>
/// Programas externos usados nos downloads, guardados em %LOCALAPPDATA%\MusicPlayer\tools:
/// - yt-dlp: baixa do YouTube
/// - ffmpeg/ffprobe: convertem para MP3 e embutem a capa
/// - Deno: o yt-dlp precisa dele para resolver os desafios em JavaScript do YouTube
/// Tudo vem das páginas oficiais de releases no GitHub e é conferido pelo SHA-256 publicado.
/// </summary>
public sealed partial class ToolManager : ObservableObject
{
    private const string YtDlpBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/";
    private const string FfmpegBase = "https://github.com/yt-dlp/FFmpeg-Builds/releases/download/latest/";
    private const string FfmpegZip = "ffmpeg-master-latest-win64-gpl-shared.zip";
    private const string DenoZipUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip";

    private static readonly HttpClient Http = CreateHttp();

    public static string ToolsDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MusicPlayer", "tools");

    public string YtDlp => Path.Combine(ToolsDir, "yt-dlp.exe");
    public string FfmpegDir => Path.Combine(ToolsDir, "ffmpeg");
    public string Deno => Path.Combine(ToolsDir, "deno.exe");
    /// <summary>Pasta para arquivos intermediários dos downloads (apagada ao cancelar/falhar).</summary>
    public string WorkDir => Path.Combine(ToolsDir, "work");

    public bool IsReady =>
        File.Exists(YtDlp) && File.Exists(Deno) &&
        File.Exists(Path.Combine(FfmpegDir, "ffmpeg.exe")) && File.Exists(Path.Combine(FfmpegDir, "ffprobe.exe"));

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    private string _status = "";
    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>Baixa o que estiver faltando. Lança exceção (com mensagem em português) se algo falhar.</summary>
    public async Task InstallAsync(CancellationToken ct = default)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            Directory.CreateDirectory(ToolsDir);

            if (!File.Exists(YtDlp))
            {
                var sums = await Http.GetStringAsync(YtDlpBase + "SHA2-256SUMS", ct);
                var file = await DownloadVerifiedAsync(YtDlpBase + "yt-dlp.exe", "yt-dlp", HashFromList(sums, "yt-dlp.exe"), ct);
                File.Move(file, YtDlp, overwrite: true);
            }

            if (!File.Exists(Path.Combine(FfmpegDir, "ffmpeg.exe")) || !File.Exists(Path.Combine(FfmpegDir, "ffprobe.exe")))
            {
                var sums = await Http.GetStringAsync(FfmpegBase + "checksums.sha256", ct);
                var zip = await DownloadVerifiedAsync(FfmpegBase + FfmpegZip, "ffmpeg", HashFromList(sums, FfmpegZip), ct);
                Status = "Extraindo ffmpeg…";
                // Só a pasta bin (ffmpeg.exe, ffprobe.exe e as DLLs). ffplay não é necessário.
                await Task.Run(() => ExtractFlat(zip, FfmpegDir,
                    e => e.FullName.Contains("/bin/") && e.Name.Length > 0 && !e.Name.StartsWith("ffplay", StringComparison.OrdinalIgnoreCase)), ct);
                File.Delete(zip);
            }

            if (!File.Exists(Deno))
            {
                var sumText = await Http.GetStringAsync(DenoZipUrl + ".sha256sum", ct);
                var match = HashLine().Match(sumText);
                if (!match.Success) throw new InvalidOperationException("não encontrei o SHA-256 publicado do Deno.");
                var zip = await DownloadVerifiedAsync(DenoZipUrl, "Deno", match.Groups[1].Value, ct);
                Status = "Extraindo Deno…";
                await Task.Run(() => ExtractFlat(zip, ToolsDir, e => e.Name.Equals("deno.exe", StringComparison.OrdinalIgnoreCase)), ct);
                File.Delete(zip);
            }

            Status = IsReady ? "Ferramentas prontas." : "Algo ficou faltando depois do download.";
        }
        catch (OperationCanceledException)
        {
            Status = "Download das ferramentas cancelado.";
            throw;
        }
        catch (Exception ex)
        {
            Status = $"Não foi possível baixar as ferramentas: {ex.Message}";
            throw;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(IsReady));
        }
    }

    /// <summary>O YouTube muda com frequência; o yt-dlp se atualiza sozinho com -U (e confere a assinatura).</summary>
    public async Task UpdateYtDlpAsync()
    {
        if (!File.Exists(YtDlp) || IsBusy) return;
        IsBusy = true;
        try
        {
            Status = "Atualizando yt-dlp…";
            var result = await ProcessRunner.RunAsync(YtDlp, ["-U"]);
            var last = result.Output.Concat(result.Errors).LastOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "";
            Status = result.ExitCode == 0
                ? (last.Contains("up to date", StringComparison.OrdinalIgnoreCase) ? "O yt-dlp já está na versão mais nova." : "yt-dlp atualizado.")
                : $"Não foi possível atualizar: {result.ErrorMessage}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string> DownloadVerifiedAsync(string url, string label, string expectedSha256, CancellationToken ct)
    {
        var temp = Path.Combine(ToolsDir, label + ".download");
        string actual;
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? 0;
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var target = File.Create(temp);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long done = 0;
            var tick = Stopwatch.StartNew();
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                sha.AppendData(buffer, 0, read);
                done += read;
                if (tick.ElapsedMilliseconds > 250)
                {
                    Status = total > 0
                        ? $"Baixando {label}… {done / 1048576.0:0} de {total / 1048576.0:0} MB"
                        : $"Baixando {label}… {done / 1048576.0:0} MB";
                    tick.Restart();
                }
            }
            actual = Convert.ToHexString(sha.GetHashAndReset());
        }

        if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(temp);
            throw new InvalidOperationException($"o arquivo do {label} não confere com o SHA-256 publicado e foi descartado.");
        }
        return temp;
    }

    private static string HashFromList(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split((char[])[' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1] == fileName && parts[0].Length == 64) return parts[0];
        }
        throw new InvalidOperationException($"não encontrei o SHA-256 publicado de {fileName}.");
    }

    private static void ExtractFlat(string zipPath, string targetDir, Func<ZipArchiveEntry, bool> include)
    {
        Directory.CreateDirectory(targetDir);
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries.Where(include))
            entry.ExtractToFile(Path.Combine(targetDir, entry.Name), overwrite: true);
    }

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MusicPlayer/0.4");
        return http;
    }

    [GeneratedRegex(@"Hash\s*:\s*([0-9A-Fa-f]{64})")]
    private static partial Regex HashLine();
}
