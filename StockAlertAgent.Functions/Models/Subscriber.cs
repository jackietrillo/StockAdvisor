namespace StockAlertAgent.Functions.Models;

public sealed class Subscriber
{
    public string Name { get; set; } = string.Empty;

    public string SenderEmail { get; set; } = string.Empty;

    public string RecipientEmail { get; set; } = string.Empty;

    /// <summary>
    /// Required. Triggers an alert when |latest_close - baseline| / baseline * 100 >= this value.
    /// Validated at startup to be in [<see cref="MinAllowed"/>, <see cref="MaxAllowed"/>].
    /// </summary>
    public double? ThresholdPercent { get; set; }

    public List<string> Tickers { get; set; } = new();

    public const double MinAllowed = 0.5;
    public const double MaxAllowed = 50.0;
}
