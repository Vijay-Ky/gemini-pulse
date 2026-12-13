using System.Text.RegularExpressions;

namespace GeminiPulse.Core.Services;

/// <summary>
/// Lightweight, thread-safe rolling file logger for diagnostics.
/// Never logs sensitive tokens or credentials.
/// </summary>
public static partial class DiagnosticLog
{
    private static readonly object Sync = new();
    private const long MaxLogBytes = 512 * 1024;

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GeminiPulse",
        "logs",
        "geminipulse.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null)
    {
        var full = ex is null ? message : $"{message}: {ex.GetType().Name} - {ex.Message}";
        Write("ERROR", full);
    }

    private static void Write(string level, string message)
    {
        try
        {
            var sanitized = RedactSensitive(message);
            var line = $"{DateTimeOffset.UtcNow:O} [{level}] {sanitized}{Environment.NewLine}";

            lock (Sync)
            {
                var dir = Path.GetDirectoryName(LogPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogBytes)
                {
                    var backup = LogPath + ".1";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(LogPath, backup);
                }

                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // Logging must never crash the application.
        }
    }

    internal static string RedactSensitive(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        return CsrfRegex().Replace(input, "$1[REDACTED]");
    }

    [GeneratedRegex(@"(x-codeium-csrf-token[=:\s]+|csrf_token[=:\s]+)[^\s,;""']+", RegexOptions.IgnoreCase)]
    private static partial Regex CsrfRegex();
}
