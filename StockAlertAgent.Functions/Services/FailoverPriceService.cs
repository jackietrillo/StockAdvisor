using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// <see cref="IPriceService"/> that tries Yahoo v8 first, then falls back to Tiingo if Yahoo
/// throws (rate limit, transient error, future blocking, etc). Implements the public
/// <see cref="IPriceService"/> contract so the orchestrator is unaware of the failover.
/// </summary>
internal sealed class FailoverPriceService : IPriceService
{
    private readonly YahooPriceService _primary;
    private readonly TiingoPriceService _fallback;
    private readonly ILogger<FailoverPriceService> _logger;

    public FailoverPriceService(
        YahooPriceService primary,
        TiingoPriceService fallback,
        ILogger<FailoverPriceService> logger)
    {
        _primary = primary;
        _fallback = fallback;
        _logger = logger;
    }

    public async Task<TickerSnapshot> GetSnapshotAsync(string ticker, int baselineDays, CancellationToken ct = default)
    {
        try
        {
            return await _primary.GetSnapshotAsync(ticker, baselineDays, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Yahoo failed for {Ticker}; falling back to Tiingo.", ticker);

            try
            {
                return await _fallback.GetSnapshotAsync(ticker, baselineDays, ct).ConfigureAwait(false);
            }
            catch (Exception fallbackEx)
            {
                _logger.LogError(fallbackEx,
                    "Both Yahoo and Tiingo failed for {Ticker}.", ticker);
                throw new AggregateException(
                    $"Both price sources failed for {ticker}.",
                    new[] { ex, fallbackEx });
            }
        }
    }
}
