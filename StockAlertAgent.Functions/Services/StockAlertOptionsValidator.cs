using Microsoft.Extensions.Options;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Validates StockAlert configuration at startup. Wired up with <c>ValidateOnStart()</c>
/// so misconfigured deployments fail loudly instead of silently no-op'ing.
/// </summary>
internal sealed class StockAlertOptionsValidator : IValidateOptions<StockAlertOptions>
{
    public ValidateOptionsResult Validate(string? name, StockAlertOptions options)
    {
        var errors = new List<string>();

        if (options.BaselineDays < 1)
            errors.Add($"StockAlert:BaselineDays must be >= 1 (got {options.BaselineDays}).");

        if (options.Subscribers is null || options.Subscribers.Count == 0)
        {
            errors.Add("StockAlert:Subscribers must contain at least one subscriber.");
            return ValidateOptionsResult.Fail(errors);
        }

        for (int i = 0; i < options.Subscribers.Count; i++)
        {
            var s = options.Subscribers[i];
            var prefix = $"StockAlert:Subscribers[{i}]({s.Name})";

            if (string.IsNullOrWhiteSpace(s.SenderEmail))
                errors.Add($"{prefix}:SenderEmail is required.");
            if (string.IsNullOrWhiteSpace(s.RecipientEmail))
                errors.Add($"{prefix}:RecipientEmail is required.");
            if (s.Tickers is null || s.Tickers.Count == 0)
                errors.Add($"{prefix}:Tickers must contain at least one symbol.");

            if (s.ThresholdPercent is null)
            {
                errors.Add(
                    $"{prefix}:ThresholdPercent is required. " +
                    $"Set it to a value in [{Subscriber.MinAllowed}, {Subscriber.MaxAllowed}].");
            }
            else if (s.ThresholdPercent.Value < Subscriber.MinAllowed ||
                     s.ThresholdPercent.Value > Subscriber.MaxAllowed)
            {
                errors.Add(
                    $"{prefix}:ThresholdPercent={s.ThresholdPercent.Value} is outside " +
                    $"the allowed range [{Subscriber.MinAllowed}, {Subscriber.MaxAllowed}].");
            }
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
