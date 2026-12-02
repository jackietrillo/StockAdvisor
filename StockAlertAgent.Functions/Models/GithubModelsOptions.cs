namespace StockAlertAgent.Functions.Models;

public sealed class GithubModelsOptions
{
    public const string SectionName = "GithubModels";

    public string Token { get; set; } = string.Empty;

    public string Endpoint { get; set; } = "https://models.github.ai/inference";

    public string ModelId { get; set; } = "openai/gpt-4o-mini";
}
