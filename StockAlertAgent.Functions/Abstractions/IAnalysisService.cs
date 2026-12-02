using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface IAnalysisService
{
    Task<string> SummarizeMoveAsync(
        TickerSnapshot snapshot,
        IReadOnlyList<NewsHeadline> headlines,
        FairValue? fairValue,
        CancellationToken ct = default);
}
