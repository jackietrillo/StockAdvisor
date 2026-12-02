namespace StockAlertAgent.Functions.Models;

public sealed record NewsHeadline(string Title, string Url, DateTimeOffset? PublishedUtc);
