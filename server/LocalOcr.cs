using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace ReportRelay;

public sealed class LocalOcr(IConfiguration configuration)
{
    private readonly SemaphoreSlim capacity = new(2);

    public async Task<Extraction?> Read(byte[] bytes, CancellationToken cancellation)
    {
        var mime = bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png"
            : bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }) ? "image/jpeg" : null;
        if (mime is null) return null;
        if (!await capacity.WaitAsync(TimeSpan.FromSeconds(3), cancellation)) throw new OcrUnavailable();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = configuration["Relay:Node"] ?? "node",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };
            process.StartInfo.ArgumentList.Add(configuration["Relay:OcrPath"] ??
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "tools", "recognize.mjs")));
            try
            {
                if (!process.Start()) throw new OcrUnavailable();
            }
            catch (Win32Exception)
            {
                throw new OcrUnavailable();
            }
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.StandardInput.BaseStream.WriteAsync(bytes, timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
                await errors;
                if (process.ExitCode != 0) throw new OcrUnavailable();
                using var json = JsonDocument.Parse(await output);
                var result = json.RootElement;
                if (result.TryGetProperty("invalid", out _)) return null;
                var text = result.TryGetProperty("text", out var recognized) ? recognized.GetString() ?? "" : "";
                return new Extraction(text, mime, !result.TryGetProperty("unavailable", out _) && text.Trim().Length > 0);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or JsonException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                cancellation.ThrowIfCancellationRequested();
                throw new OcrUnavailable();
            }
        }
        finally
        {
            capacity.Release();
        }
    }
}

public sealed class OcrUnavailable : Exception;
