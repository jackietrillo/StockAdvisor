namespace StockAlertAgent.Functions.Models;

public sealed record TickerSnapshot(
    string Ticker,
    decimal CurrentPrice,
    decimal BaselineAverage,
    double DeltaPercent,
    DateTime AsOfUtc)
{
    /// <summary>
    /// True when the absolute move is at or beyond the threshold, i.e., a notable move in
    /// either direction. <see cref="DeltaPercent"/> retains its sign for downstream display.
    /// </summary>
    public bool MeetsThreshold(double thresholdPercent) =>
        Math.Abs(DeltaPercent) >= thresholdPercent;
}
