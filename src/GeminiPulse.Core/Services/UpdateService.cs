using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace GeminiPulse.Core.Services;

public sealed class UpdateCheckResult
{
    public bool UpdateAvailable { get; init; }
    public Version CurrentVersion { get; init; } = new(1, 0, 0);
    public Version? LatestVersion { get; init; }
    public string? TagName { get; init; }
    public string? InstallerUrl { get; init; }
    public string? InstallerFileName { get; init; }
    public string? ChecksumUrl { get; init; }
    public string? ReleaseUrl { get; init; }
    public string? ReleaseNotes { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class UpdateService : IDisposable
{
    public const string DefaultRepoOwner = "Vijay-Ky";
    public const string DefaultRepoName = "gemini-pulse";

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly string _latestReleaseApiUrl;
    private readonly string _updatesDir;
    private readonly Version _currentVersion;
    private System.Threading.Timer? _timer;
    private int _isChecking;

    public Version CurrentVersion => _currentVersion;

    public event EventHandler<UpdateCheckResult>? UpdateFound;

    public UpdateService(
        Version? currentVersion = null,
        string repoOwner = DefaultRepoOwner,
        string repoName = DefaultRepoName,
        HttpClient? httpClient = null,
        string? customUpdatesDirectory = null)
    {
        _currentVersion = NormalizeVersion(currentVersion ?? GetEntryAssemblyVersion());
        _latestReleaseApiUrl = $"https://api.github.com/repos/{repoOwner}/{repoName}/releases/latest";
        _updatesDir = customUpdatesDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GeminiPulse",
            "updates");

        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.Add(
                new ProductInfoHeaderValue("GeminiPulse", _currentVersion.ToString(3)));
            _http.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            _ownsHttpClient = true;
        }
    }

    public static Version GetEntryAssemblyVersion()
    {
        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer) && TryParseVersion(infoVer, out var parsedInfo))
            return parsedInfo;

        var v = asm.GetName().Version;
        return v is not null ? NormalizeVersion(v) : new Version(1, 0, 0);
    }

    public static Version NormalizeVersion(Version v) =>
        new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    public static bool TryParseVersion(string? raw, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var cleaned = raw.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
            cleaned = cleaned[1..];

        // Strip pre-release/build metadata (e.g. 1.2.0+abc123 or 1.2.0-beta.1)
        var cutIdx = cleaned.IndexOfAny(['+', '-']);
        if (cutIdx >= 0)
            cleaned = cleaned[..cutIdx];

        if (!Version.TryParse(cleaned, out var parsed))
            return false;

        version = NormalizeVersion(parsed);
        return true;
    }

    public void StartPeriodicChecks(TimeSpan initialDelay, TimeSpan interval)
    {
        StopPeriodicChecks();
        _timer = new System.Threading.Timer(async _ =>
        {
            var result = await CheckForUpdateAsync();
            if (result.UpdateAvailable)
                UpdateFound?.Invoke(this, result);
        }, null, initialDelay, interval);
    }

    public void StopPeriodicChecks()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        if (Interlocked.CompareExchange(ref _isChecking, 1, 0) != 0)
        {
            return new UpdateCheckResult
            {
                UpdateAvailable = false,
                CurrentVersion = _currentVersion,
                ErrorMessage = "Update check already in progress."
            };
        }

        try
        {
            using var resp = await _http.GetAsync(_latestReleaseApiUrl, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    UpdateAvailable = false,
                    CurrentVersion = _currentVersion,
                    ErrorMessage = $"GitHub API returned HTTP {(int)resp.StatusCode}."
                };
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseLatestReleaseJson(json, _currentVersion);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                UpdateAvailable = false,
                CurrentVersion = _currentVersion,
                ErrorMessage = ex.Message
            };
        }
        finally
        {
            Interlocked.Exchange(ref _isChecking, 0);
        }
    }

    public static UpdateCheckResult ParseLatestReleaseJson(string json, Version currentVersion)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
            {
                return new UpdateCheckResult
                {
                    UpdateAvailable = false,
                    CurrentVersion = normalizedCurrent
                };
            }

            if (root.TryGetProperty("prerelease", out var preProp) && preProp.GetBoolean())
            {
                return new UpdateCheckResult
                {
                    UpdateAvailable = false,
                    CurrentVersion = normalizedCurrent
                };
            }

            var tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (!TryParseVersion(tagName, out var latestVersion))
            {
                return new UpdateCheckResult
                {
                    UpdateAvailable = false,
                    CurrentVersion = normalizedCurrent,
                    ErrorMessage = $"Unable to parse release tag '{tagName}'."
                };
            }

            var releaseUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
            var body = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() : null;

            string? installerUrl = null;
            string? installerName = null;
            string? checksumUrl = null;

            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsProp.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                    var dl = asset.TryGetProperty("browser_download_url", out var dProp) ? dProp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl))
                        continue;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        installerName = name;
                        installerUrl = dl;
                    }
                    else if (string.Equals(name, "checksums.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        checksumUrl = dl;
                    }
                }
            }

            var isNewer = latestVersion > normalizedCurrent && !string.IsNullOrWhiteSpace(installerUrl);
            return new UpdateCheckResult
            {
                UpdateAvailable = isNewer,
                CurrentVersion = normalizedCurrent,
                LatestVersion = latestVersion,
                TagName = tagName,
                InstallerUrl = installerUrl,
                InstallerFileName = installerName,
                ChecksumUrl = checksumUrl,
                ReleaseUrl = releaseUrl,
                ReleaseNotes = body
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                UpdateAvailable = false,
                CurrentVersion = normalizedCurrent,
                ErrorMessage = $"Failed to parse release metadata: {ex.Message}"
            };
        }
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerUrl))
            throw new InvalidOperationException("No installer download URL available.");

        Directory.CreateDirectory(_updatesDir);
        var fileName = string.IsNullOrWhiteSpace(update.InstallerFileName)
            ? $"GeminiPulse-Setup-{update.LatestVersion?.ToString(3) ?? "latest"}.exe"
            : Path.GetFileName(update.InstallerFileName);

        var targetPath = Path.Combine(_updatesDir, fileName);
        var tempPath = targetPath + ".tmp";

        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        downloadClient.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("GeminiPulse", _currentVersion.ToString(3)));

        using var resp = await downloadClient.GetAsync(update.InstallerUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength;
        await using (var contentStream = await resp.Content.ReadAsStreamAsync(ct))
        await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;
            while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                totalRead += bytesRead;
                if (totalBytes.HasValue && totalBytes.Value > 0)
                    progress?.Report((double)totalRead / totalBytes.Value);
            }
        }

        if (!string.IsNullOrWhiteSpace(update.ChecksumUrl))
        {
            var expectedHash = await FetchExpectedSha256Async(downloadClient, update.ChecksumUrl, fileName, ct);
            if (!string.IsNullOrWhiteSpace(expectedHash))
            {
                await using var verifyStream = File.OpenRead(tempPath);
                var actualBytes = await SHA256.HashDataAsync(verifyStream, ct);
                var actualHash = Convert.ToHexString(actualBytes).ToLowerInvariant();
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tempPath);
                    throw new InvalidOperationException(
                        $"Installer SHA-256 mismatch (expected {expectedHash}, got {actualHash}).");
                }
            }
        }

        File.Move(tempPath, targetPath, overwrite: true);
        progress?.Report(1.0);
        return targetPath;
    }

    private static async Task<string?> FetchExpectedSha256Async(
        HttpClient client,
        string checksumUrl,
        string fileName,
        CancellationToken ct)
    {
        var text = await client.GetStringAsync(checksumUrl, ct);
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && string.Equals(parts[1].TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase))
                return parts[0].Trim();
        }
        return null;
    }

    public static bool LaunchSilentInstaller(string installerPath)
    {
        if (!File.Exists(installerPath))
            return false;

        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CLOSEAPPLICATIONS /LAUNCH",
            UseShellExecute = true
        };
        Process.Start(psi);
        return true;
    }

    public void Dispose()
    {
        StopPeriodicChecks();
        if (_ownsHttpClient)
            _http.Dispose();
    }
}
