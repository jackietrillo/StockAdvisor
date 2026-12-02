namespace StockAlertAgent.Functions.Models;

/// <summary>
/// Azure OpenAI connection settings. The app calls the resource's OpenAI-compatible
/// v1 API (<c>{Endpoint}/openai/v1/</c>), so the standard OpenAI SDK works unchanged.
/// </summary>
public sealed class AzureOpenAIOptions
{
    public const string SectionName = "AzureOpenAI";

    /// <summary>Resource endpoint, for example https://my-resource.openai.azure.com/</summary>
    public string Endpoint { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Name of the model deployment in the Azure OpenAI resource.</summary>
    public string Deployment { get; set; } = string.Empty;

    public Uri V1Endpoint => new(Endpoint.TrimEnd('/') + "/openai/v1/");
}
