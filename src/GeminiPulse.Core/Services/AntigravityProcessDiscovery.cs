using System.Diagnostics;
using System.Text.Json;

namespace GeminiPulse.Core.Services;

public sealed record AntigravityEndpointInfo(
    int ProcessId,
    int HttpsPort,
    int HttpPort,
    string CsrfToken,
    string? LsVersion);

public enum DiscoveryStatus
{
    Found,
    AntigravityNotRunning,
    DaemonMetadataMissing
}

public sealed record DiscoveryResult(
    DiscoveryStatus Status,
    AntigravityEndpointInfo? Endpoint = null,
    string? Message = null);

public static class AntigravityProcessDiscovery
{
    private static readonly string[] ProcessNames =
    [
        "language_server",
        "language_server_windows_x64"
    ];

    public static DiscoveryResult Discover()
    {
        var runningPids = new HashSet<int>();
        foreach (var name in ProcessNames)
        {
            try
            {
                foreach (var proc in Process.GetProcessesByName(name))
                {
                    using (proc)
                    {
                        runningPids.Add(proc.Id);
                    }
                }
            }
            catch
            {
                // Ignore inaccessible process entries
            }
        }

        if (runningPids.Count == 0)
        {
            return new DiscoveryResult(
                DiscoveryStatus.AntigravityNotRunning,
                Message: "Antigravity language server is not running.");
        }

        var daemonDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gemini", "antigravity", "daemon");

        if (!Directory.Exists(daemonDir))
        {
            return new DiscoveryResult(
                DiscoveryStatus.DaemonMetadataMissing,
                Message: "Antigravity daemon metadata directory not found.");
        }

        var files = new DirectoryInfo(daemonDir)
            .GetFiles("hub_*.json")
            .OrderByDescending(f => f.LastWriteTimeUtc);

        foreach (var file in files)
        {
            try
            {
                using var stream = File.OpenRead(file.FullName);
                using var doc = JsonDocument.Parse(stream);
                var root = doc.RootElement;

                if (!root.TryGetProperty("pid", out var pidProp) || !pidProp.TryGetInt32(out var pid))
                    continue;

                if (!runningPids.Contains(pid))
                    continue;

                var httpsPort = root.TryGetProperty("httpsPort", out var hp) && hp.TryGetInt32(out var hpVal) ? hpVal : 0;
                var httpPort = root.TryGetProperty("httpPort", out var htp) && htp.TryGetInt32(out var htpVal) ? htpVal : 0;
                var csrf = root.TryGetProperty("csrfToken", out var csrfProp) ? csrfProp.GetString() : null;
                var lsVersion = root.TryGetProperty("lsVersion", out var verProp) ? verProp.GetString() : null;

                if (string.IsNullOrWhiteSpace(csrf) || (httpsPort <= 0 && httpPort <= 0))
                    continue;

                return new DiscoveryResult(
                    DiscoveryStatus.Found,
                    new AntigravityEndpointInfo(pid, httpsPort, httpPort, csrf, lsVersion));
            }
            catch
            {
                // Skip malformed or locked hub_*.json files
            }
        }

        return new DiscoveryResult(
            DiscoveryStatus.DaemonMetadataMissing,
            Message: "No matching active Antigravity daemon metadata found.");
    }
}
