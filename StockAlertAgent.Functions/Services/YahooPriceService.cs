using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Calls Yahoo Finance's public v8 chart endpoint directly via HttpClient.
/// This is the same JSON endpoint the public Yahoo Finance website uses; it does not
/// require a crumb/cookie (unlike the locked-down v7 download endpoint that the
/// YahooFinanceApi NuGet was hitting).
/// </summary>
internal sealed class YahooPriceService
{
    private const string PathFormat = "v8/finance/chart/{0}?interval=1d&range=1mo";

    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<YahooPriceService> _logger;

    public YahooPriceService(IHttpClientFactory httpFactory, ILogger<YahooPriceService> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task<TickerSnapshot> GetSnapshotAsync(string ticker, int baselineDays, CancellationToken ct)
    {
        if (baselineDays < 1) throw new ArgumentOutOfRangeException(nameof(baselineDays));

        var client = _httpFactory.CreateClient("yahoo");
        var path = string.Format(PathFormat, Uri.EscapeDataString(ticker));

        ChartResponse? payload;
        try
        {
            payload = await client.GetFromJsonAsync<ChartResponse>(path, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                $"Yahoo v8 chart request failed for {ticker}: {ex.Message}", ex);
        }

        var result = payload?.Chart?.Result?.FirstOrDefault()
            ?? throw new InvalidOperationException($"Yahoo returned no chart result for {ticker}.");
        var quote = result.Indicators?.Quote?.FirstOrDefault()
            ?? throw new InvalidOperationException($"Yahoo returned no quote block for {ticker}.");
        var closes = quote.Close
            ?? throw new InvalidOperationException($"Yahoo returned no closes for {ticker}.");
        var stamps = result.Timestamp
            ?? throw new InvalidOperationException($"Yahoo returned no timestamps for {ticker}.");

        var ordered = stamps
            .Zip(closes, (t, c) => (Time: t, Close: c))
            .Where(p => p.Close.HasValue)
            .Select(p => (Time: DateTimeOffset.FromUnixTimeSeconds(p.Time).UtcDateTime, Close: (decimal)p.Close!.Value))
            .OrderBy(p => p.Time)
            .ToList();

        if (ordered.Count == 0)
            throw new InvalidOperationException($"No usable closes in Yahoo response for {ticker}.");

        var latest = ordered[^1];

        var window = ordered
            .Take(ordered.Count - 1)
            .TakeLast(baselineDays)
            .Select(p => p.Close)
            .ToList();

        if (window.Count == 0)
            throw new InvalidOperationException(
                $"Not enough Yahoo history to compute {baselineDays}-day baseline for {ticker}.");

        var baseline = window.Average();
        var deltaPct = baseline == 0m ? 0d : (double)((latest.Close - baseline) / baseline) * 100d;

        _logger.LogInformation(
            "Yahoo snapshot {Ticker}: current={Current:F2} baseline({Days}d)={Baseline:F2} delta={Delta:F2}%",
            ticker, latest.Close, baselineDays, baseline, deltaPct);

        return new TickerSnapshot(ticker, latest.Close, baseline, deltaPct, latest.Time);
    }

    private sealed class ChartResponse
    {
        [JsonPropertyName("chart")] public ChartBlock? Chart { get; set; }
    }
    private sealed class ChartBlock
    {
        [JsonPropertyName("result")] public List<ChartResult>? Result { get; set; }
        [JsonPropertyName("error")] public object? Error { get; set; }
    }
    private sealed class ChartResult
    {
        [JsonPropertyName("timestamp")] public List<long>? Timestamp { get; set; }
        [JsonPropertyName("indicators")] public Indicators? Indicators { get; set; }
    }
    private sealed class Indicators
    {
        [JsonPropertyName("quote")] public List<QuoteBlock>? Quote { get; set; }
    }
    private sealed class QuoteBlock
    {
        [JsonPropertyName("close")] public List<double?>? Close { get; set; }
    }
}
