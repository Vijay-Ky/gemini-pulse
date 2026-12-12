using GeminiPulse.Core.Models;

namespace GeminiPulse.Core.Services;

public interface IQuotaProvider
{
    Task<QuotaSnapshot> GetQuotaAsync(CancellationToken cancellationToken = default);
}
