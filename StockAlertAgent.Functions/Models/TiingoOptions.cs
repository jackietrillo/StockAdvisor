namespace StockAlertAgent.Functions.Models;

public sealed class TiingoOptions
{
    public const string SectionName = "Tiingo";

    public string ApiKey { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = "https://api.tiingo.com/";
}
