using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface IAnalysisService
{
    /// <summary>
    /// Investigates why <paramref name="snapshot"/> moved and returns the analysis, including
    /// the headlines and fair value gathered along the way. Must not throw for ordinary
    /// failures; implementations fall back to a plain description of the move.
    /// </summary>
    Task<TickerAnalysis> AnalyzeMoveAsync(
        TickerSnapshot snapshot,
        int baselineDays,
        CancellationToken ct = default);
}
