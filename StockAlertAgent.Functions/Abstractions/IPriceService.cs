using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface IPriceService
{
    /// <summary>
    /// Returns the latest close + rolling average over <paramref name="baselineDays"/> trading days
    /// (the average is computed over the <i>previous</i> baselineDays closes, not including today).
    /// </summary>
    Task<TickerSnapshot> GetSnapshotAsync(string ticker, int baselineDays, CancellationToken ct = default);
}
