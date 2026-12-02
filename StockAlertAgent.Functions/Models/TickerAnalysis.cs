namespace StockAlertAgent.Functions.Models;

public sealed record TickerAnalysis(
    TickerSnapshot Snapshot,
    IReadOnlyList<NewsHeadline> Headlines,
    FairValue? FairValue,
    string AiSummary);
