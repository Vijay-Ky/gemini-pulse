using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public sealed class AntigravityQuotaProvider : IQuotaProvider, IDisposable
{
    private readonly HttpClient _httpClient;

    public AntigravityQuotaProvider()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(3),
            SslOptions = new SslClientAuthenticationOptions
            {
                // Scoped strictly to loopback Antigravity local language server
                RemoteCertificateValidationCallback = (sender, _, _, errors) =>
                {
                    if (errors == SslPolicyErrors.None) return true;
                    if (sender is SslStream ssl &&
                        ssl.TargetHostName is "127.0.0.1" or "localhost")
                    {
                        return true;
                    }
                    return false;
                }
            }
        };

        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(5)
        };
    }

    public async Task<QuotaSnapshot> GetQuotaAsync(CancellationToken cancellationToken = default)
    {
        var discovery = AntigravityProcessDiscovery.Discover();
        if (discovery.Status == DiscoveryStatus.AntigravityNotRunning)
        {
            return new QuotaSnapshot
            {
                ConnectionState = ConnectionState.AntigravityNotRunning,
                ErrorMessage = discovery.Message,
                RetrievedAtUtc = DateTimeOffset.UtcNow
            };
        }

        if (discovery.Status != DiscoveryStatus.Found || discovery.Endpoint is null)
        {
            return new QuotaSnapshot
            {
                ConnectionState = ConnectionState.AuthenticationUnavailable,
                ErrorMessage = discovery.Message ?? "Antigravity session metadata unavailable.",
                RetrievedAtUtc = DateTimeOffset.UtcNow
            };
        }

        var ep = discovery.Endpoint;
        var baseUrl = ep.HttpsPort > 0
            ? $"https://127.0.0.1:{ep.HttpsPort}"
            : $"http://127.0.0.1:{ep.HttpPort}";

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl}/exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary");

            request.Headers.Add("x-codeium-csrf-token", ep.CsrfToken);
            request.Headers.Add("Connect-Protocol-Version", "1");
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new QuotaSnapshot
                {
                    ConnectionState = ConnectionState.AuthenticationUnavailable,
                    ErrorMessage = $"Local Antigravity service returned {(int)response.StatusCode}.",
                    RetrievedAtUtc = DateTimeOffset.UtcNow
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                return new QuotaSnapshot
                {
                    ConnectionState = ConnectionState.QuotaServiceUnavailable,
                    ErrorMessage = $"Quota endpoint returned HTTP {(int)response.StatusCode}.",
                    RetrievedAtUtc = DateTimeOffset.UtcNow
                };
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var (planName, email, avatarUrl) = await TryGetUserProfileAsync(baseUrl, ep.CsrfToken, cancellationToken).ConfigureAwait(false);
            return ParseQuotaSummaryJson(json, planName ?? "Google AI Pro", email, avatarUrl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            return new QuotaSnapshot
            {
                ConnectionState = ConnectionState.QuotaServiceUnavailable,
                ErrorMessage = $"Unable to reach local Antigravity service: {ex.Message}",
                RetrievedAtUtc = DateTimeOffset.UtcNow
            };
        }
        catch (Exception ex)
        {
            return new QuotaSnapshot
            {
                ConnectionState = ConnectionState.SyncError,
                ErrorMessage = $"Failed to parse quota response: {ex.Message}",
                RetrievedAtUtc = DateTimeOffset.UtcNow
            };
        }
    }

    private async Task<(string? PlanName, string? Email, string? AvatarUrl)> TryGetUserProfileAsync(
        string baseUrl, string csrfToken, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl}/exa.language_server_pb.LanguageServerService/GetUserStatus");
            req.Headers.Add("x-codeium-csrf-token", csrfToken);
            req.Headers.Add("Connect-Protocol-Version", "1");
            req.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            using var resp = await _httpClient.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return (null, null, null);

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("userStatus", out var us))
                return (null, null, null);

            var email = us.TryGetProperty("email", out var em) ? em.GetString() : null;
            var avatar = us.TryGetProperty("profilePictureUrl", out var pic) ? pic.GetString() : null;
            string? plan = null;
            if (us.TryGetProperty("userTier", out var tier) && tier.TryGetProperty("name", out var tn))
                plan = tn.GetString();

            return (plan, email, avatar);
        }
        catch
        {
            return (null, null, null);
        }
    }

    public static QuotaSnapshot ParseQuotaSummaryJson(
        string json,
        string? planName = null,
        string? userEmail = null,
        string? profilePictureUrl = null)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("response", out var responseEl))
            responseEl = root;

        var groups = new List<QuotaGroup>();

        if (responseEl.TryGetProperty("groups", out var groupsEl) && groupsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var gEl in groupsEl.EnumerateArray())
            {
                var displayName = gEl.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : "";
                var description = gEl.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "";
                var isGemini = displayName.Contains("Gemini", StringComparison.OrdinalIgnoreCase);

                var buckets = new List<QuotaBucket>();
                if (gEl.TryGetProperty("buckets", out var bucketsEl) && bucketsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var bEl in bucketsEl.EnumerateArray())
                    {
                        var bucketId = bEl.TryGetProperty("bucketId", out var bid) ? bid.GetString() ?? "" : "";
                        var bName = bEl.TryGetProperty("displayName", out var bdn) ? bdn.GetString() ?? "" : "";
                        var bDesc = bEl.TryGetProperty("description", out var bds) ? bds.GetString() ?? "" : "";
                        var window = bEl.TryGetProperty("window", out var win) ? win.GetString() ?? "" : "";

                        double remainingFraction = 0.0;
                        if (bEl.TryGetProperty("remainingFraction", out var rf) && rf.TryGetDouble(out var rfVal))
                        {
                            remainingFraction = double.IsNaN(rfVal) || double.IsInfinity(rfVal)
                                ? 0.0
                                : Math.Clamp(rfVal, 0.0, 1.0);
                        }

                        DateTimeOffset? resetTime = null;
                        if (bEl.TryGetProperty("resetTime", out var rt) &&
                            rt.ValueKind == JsonValueKind.String &&
                            DateTimeOffset.TryParse(rt.GetString(), out var parsedRt))
                        {
                            resetTime = parsedRt.ToUniversalTime();
                        }

                        if (bucketId.StartsWith("gemini", StringComparison.OrdinalIgnoreCase))
                            isGemini = true;

                        buckets.Add(new QuotaBucket
                        {
                            BucketId = bucketId,
                            DisplayName = bName,
                            Description = bDesc,
                            Window = window,
                            RemainingFraction = remainingFraction,
                            ResetTimeUtc = resetTime
                        });
                    }
                }

                groups.Add(new QuotaGroup
                {
                    DisplayName = displayName,
                    Description = description,
                    IsGeminiGroup = isGemini,
                    Buckets = buckets
                });
            }
        }

        var geminiBuckets = groups
            .Where(g => g.IsGeminiGroup)
            .SelectMany(g => g.Buckets)
            .ToList();

        var fiveHour = geminiBuckets
            .Where(b => b.Window.Equals("5h", StringComparison.OrdinalIgnoreCase) ||
                        b.BucketId.Contains("5h", StringComparison.OrdinalIgnoreCase))
            .OrderBy(b => b.RemainingFraction)
            .FirstOrDefault();

        var weekly = geminiBuckets
            .Where(b => b.Window.Equals("weekly", StringComparison.OrdinalIgnoreCase) ||
                        b.BucketId.Contains("weekly", StringComparison.OrdinalIgnoreCase))
            .OrderBy(b => b.RemainingFraction)
            .FirstOrDefault();

        return new QuotaSnapshot
        {
            ConnectionState = ConnectionState.Connected,
            PlanName = planName,
            UserEmail = userEmail,
            ProfilePictureUrl = profilePictureUrl,
            RetrievedAtUtc = DateTimeOffset.UtcNow,
            FiveHourBucket = fiveHour,
            WeeklyBucket = weekly,
            Groups = groups
        };
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
