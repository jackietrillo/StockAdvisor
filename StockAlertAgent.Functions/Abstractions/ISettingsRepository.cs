using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

/// <summary>
/// Source of the per-run configuration: thresholds + the list of subscribers and their tickers.
/// V1 is config-backed; Phase A swaps in a Table Storage / Cosmos implementation without
/// touching anything else.
/// </summary>
public interface ISettingsRepository
{
    Task<StockAlertOptions> GetAsync(CancellationToken ct = default);
}
