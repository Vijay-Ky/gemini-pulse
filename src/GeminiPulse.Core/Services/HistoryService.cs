using System.Globalization;
using System.Text;
using System.Text.Json;
using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public sealed class HistoryService
{
    private readonly string _historyPath;

    public HistoryService(string? customDbPath = null)
    {
        _historyPath = customDbPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "GeminiPulse",
            "history.jsonl");

        Directory.CreateDirectory(Path.GetDirectoryName(_historyPath)!);
    }

    public void RecordSnapshot(QuotaSnapshot snapshot)
    {
        if (snapshot.IsDemo || snapshot.IsStale) return;

        var entry = new UsageHistoryEntry
        {
            TimestampUtc = snapshot.RetrievedAtUtc,
            FiveHourRemainingPct = snapshot.FiveHourBucket?.RemainingPercentage,
            WeeklyRemainingPct = snapshot.WeeklyBucket?.RemainingPercentage,
            FiveHourResetUtc = snapshot.FiveHourBucket?.ResetTimeUtc,
            WeeklyResetUtc = snapshot.WeeklyBucket?.ResetTimeUtc,
            ConnectionState = snapshot.ConnectionState.ToString(),
            PlanName = snapshot.PlanName
        };

        var line = JsonSerializer.Serialize(entry);
        File.AppendAllText(_historyPath, line + Environment.NewLine, Encoding.UTF8);
    }

    public List<UsageHistoryEntry> GetEntriesSince(DateTimeOffset sinceUtc)
    {
        var list = new List<UsageHistoryEntry>();
        if (!File.Exists(_historyPath)) return list;

        foreach (var line in File.ReadLines(_historyPath, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var entry = JsonSerializer.Deserialize<UsageHistoryEntry>(line);
                if (entry is not null && entry.TimestampUtc >= sinceUtc)
                    list.Add(entry);
            }
            catch
            {
                // Skip malformed lines
            }
        }
        return list.OrderBy(e => e.TimestampUtc).ToList();
    }

    public void ClearHistory()
    {
        if (File.Exists(_historyPath))
            File.Delete(_historyPath);
    }

    public string ExportCsv(DateTimeOffset sinceUtc)
    {
        var entries = GetEntriesSince(sinceUtc);
        var sb = new StringBuilder();
        sb.AppendLine("TimestampUtc,FiveHourRemainingPct,WeeklyRemainingPct,FiveHourResetUtc,WeeklyResetUtc,ConnectionState,PlanName");
        foreach (var e in entries)
        {
            sb.AppendLine(string.Join(",",
                e.TimestampUtc.ToString("O"),
                e.FiveHourRemainingPct?.ToString("F2", CultureInfo.InvariantCulture) ?? "",
                e.WeeklyRemainingPct?.ToString("F2", CultureInfo.InvariantCulture) ?? "",
                e.FiveHourResetUtc?.ToString("O") ?? "",
                e.WeeklyResetUtc?.ToString("O") ?? "",
                e.ConnectionState,
                e.PlanName ?? ""));
        }
        return sb.ToString();
    }
}
