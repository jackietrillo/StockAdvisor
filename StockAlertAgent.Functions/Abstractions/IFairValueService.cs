using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface IFairValueService
{
    /// <summary>
    /// Returns a model-derived intrinsic value for the ticker, or <c>null</c> when
    /// unavailable (provider down, ticker uncovered, key not configured, etc.).
    /// Implementations must not throw on transient failures; they should log + return null.
    /// </summary>
    Task<FairValue?> GetFairValueAsync(string ticker, CancellationToken ct = default);
}
