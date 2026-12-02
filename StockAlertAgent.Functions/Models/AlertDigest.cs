namespace StockAlertAgent.Functions.Models;

public sealed record AlertDigest(
    Subscriber Subscriber,
    IReadOnlyList<TickerAnalysis> Movers,
    DateTimeOffset GeneratedAt)
{
    public bool HasAnyAlerts => Movers.Count > 0;
}
