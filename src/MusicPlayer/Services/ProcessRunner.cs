using System.Diagnostics;
using System.Text;

namespace MusicPlayer.Services;

public sealed record ProcessResult(int ExitCode, IReadOnlyList<string> Output, IReadOnlyList<string> Errors)
{
    /// <summary>Mensagem de erro mais útil que o programa escreveu (linhas "ERROR:" do yt-dlp, ou a última).</summary>
    public string ErrorMessage =>
        Errors.LastOrDefault(l => l.StartsWith("ERROR:"))?["ERROR:".Length..].Trim()
        ?? Errors.LastOrDefault(l => !string.IsNullOrWhiteSpace(l))
        ?? $"o programa terminou com código {ExitCode}";
}

/// <summary>Roda um programa de linha de comando sem janela, lendo a saída linha a linha (UTF-8).</summary>
public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string exe, IEnumerable<string> args,
        Action<string>? onOutputLine = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";

        var output = new List<string>();
        var errors = new List<string>();
        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (output) output.Add(e.Data);
            onOutputLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (errors) errors.Add(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using (ct.Register(() => { try { process.Kill(entireProcessTree: true); } catch { } }))
        {
            await process.WaitForExitAsync(CancellationToken.None);
        }
        ct.ThrowIfCancellationRequested();

        lock (output) lock (errors) return new ProcessResult(process.ExitCode, output.ToList(), errors.ToList());
    }
}
