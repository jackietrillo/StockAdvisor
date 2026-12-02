namespace StockAlertAgent.Functions.Models;

public sealed class GmailOptions
{
    public const string SectionName = "Gmail";

    public string AppPassword { get; set; } = string.Empty;

    public string Host { get; set; } = "smtp.gmail.com";

    public int Port { get; set; } = 587;
}
