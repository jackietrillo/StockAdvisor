namespace StockAlertAgent.Functions.Models;

public sealed class StockAlertOptions
{
    public const string SectionName = "StockAlert";

    public int BaselineDays { get; set; } = 7;

    public List<Subscriber> Subscribers { get; set; } = new();
}
