using System.ServiceModel.Syndication;
using System.Xml;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

internal sealed class GoogleNewsService : INewsService
{
    // Google News RSS search. `q={ticker}+stock` keeps results business-relevant
    // (a bare ticker like "F" or "T" otherwise pulls in unrelated noise).
    private const string FeedUrlFormat =
        "https://news.google.com/rss/search?q={0}+stock&hl=en-US&gl=US&ceid=US:en";

    private readonly HttpClient _http;
    private readonly ILogger<GoogleNewsService> _logger;

    public GoogleNewsService(HttpClient http, ILogger<GoogleNewsService> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<IReadOnlyList<NewsHeadline>> GetHeadlinesAsync(
        string ticker, int maxItems, CancellationToken ct = default)
    {
        var url = string.Format(FeedUrlFormat, Uri.EscapeDataString(ticker));

        try
        {
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            var feed = SyndicationFeed.Load(reader);

            return feed.Items
                .Take(maxItems)
                .Select(i => new NewsHeadline(
                    Title: i.Title?.Text ?? string.Empty,
                    Url: i.Links.FirstOrDefault()?.Uri.ToString() ?? string.Empty,
                    PublishedUtc: i.PublishDate == default ? null : i.PublishDate))
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch news for {Ticker}", ticker);
            return Array.Empty<NewsHeadline>();
        }
    }
}
