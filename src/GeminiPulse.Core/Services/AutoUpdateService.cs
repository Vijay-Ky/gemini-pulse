using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace GeminiPulse.Core.Services;

public sealed class AutoUpdateService : IDisposable
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/Vijay-Ky/gemini-pulse/releases/latest";
    private readonly HttpClient _http;

    public AutoUpdateService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GeminiPulse/1.1");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<bool> CheckAndApplyUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetStringAsync(LatestReleaseUrl, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("tag_name", out var tagProp)) return false;
            var tag = tagProp.GetString()?.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latestVersion)) return false;

            var currentVersion = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 1, 0);
            if (latestVersion <= currentVersion) return false;

            string? downloadUrl = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonArrayKindCompat())
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (string.Equals(name, "GeminiPulse.exe", StringComparison.OrdinalIgnoreCase) &&
                        asset.TryGetProperty("browser_download_url", out var urlProp))
                    {
                        downloadUrl = urlProp.GetString();
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(downloadUrl)) return false;

            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe)) return false;

            var tempExe = Path.Combine(Path.GetTempPath(), "GeminiPulse_update.exe");
            var bytes = await _http.GetByteArrayAsync(downloadUrl, ct).ConfigureAwait(false);
            await File.WriteAllBytesAsync(tempExe, bytes, ct).ConfigureAwait(false);

            var pid = Environment.ProcessId;
            var script = $"Start-Sleep -Milliseconds 1200; Wait-Process -Id {pid} -ErrorAction SilentlyContinue; Move-Item -Force '{tempExe}' '{currentExe}'; Start-Process '{currentExe}'";
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{script}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static JsonValueKind JsonArrayKindCompat() => JsonValueKind.Array;

    public void Dispose() => _http.Dispose();
}
