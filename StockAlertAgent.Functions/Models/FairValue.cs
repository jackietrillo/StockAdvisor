namespace StockAlertAgent.Functions.Models;

/// <summary>
/// A model-derived fair (intrinsic) value estimate for a ticker. Distinct from a
/// sell-side analyst price target: this is "what the company is worth based on
/// fundamentals," not "where analysts think the market price will be next year."
/// </summary>
public sealed record FairValue(
    string Ticker,
    decimal IntrinsicValue,
    decimal? ProviderMarketPrice,
    DateOnly AsOf,
    string Source)
{
    /// <summary>
    /// Percent the <paramref name="currentPrice"/> sits above (positive) or below
    /// (negative) this intrinsic value. Returns null when intrinsic is non-positive.
    /// </summary>
    public double? PremiumPercentVs(decimal currentPrice) =>
        IntrinsicValue <= 0m
            ? null
            : (double)((currentPrice - IntrinsicValue) / IntrinsicValue) * 100d;
}
