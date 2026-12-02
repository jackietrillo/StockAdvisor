using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Tiingo daily prices: <c>GET /tiingo/daily/{ticker}/prices?startDate=YYYY-MM-DD</c>.
/// Auth via <c>Authorization: Token &lt;api-key&gt;</c> header (configured on the named
/// HttpClient in <see cref="Program"/>). Free tier ~500 req/day; well within our usage.
/// </summary>
internal sealed class TiingoPriceService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<TiingoPriceService> _logger;

    public TiingoPriceService(IHttpClientFactory httpFactory, ILogger<TiingoPriceService> logger)
    {
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task<TickerSnapshot> GetSnapshotAsync(string ticker, int baselineDays, CancellationToken ct)
    {
        if (baselineDays < 1) throw new ArgumentOutOfRangeException(nameof(baselineDays));

        var client = _httpFactory.CreateClient("tiingo");

        // Pull ~3x the calendar days so weekends/holidays don't starve the window.
        var lookbackDays = Math.Max(baselineDays * 3, baselineDays + 10);
        var start = DateTime.UtcNow.Date.AddDays(-lookbackDays);
        var path = $"tiingo/daily/{Uri.EscapeDataString(ticker)}/prices?startDate={start:yyyy-MM-dd}";

        List<DailyBar>? bars;
        try
        {
            bars = await client.GetFromJsonAsync<List<DailyBar>>(path, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException(
                $"Tiingo request failed for {ticker}: {ex.Message}", ex);
        }

        if (bars is null || bars.Count == 0)
            throw new InvalidOperationException($"Tiingo returned no bars for {ticker}.");

        var ordered = bars
            .OrderBy(b => b.Date)
            .Select(b => (Time: b.Date.UtcDateTime, Close: (decimal)b.Close))
            .ToList();

        var latest = ordered[^1];

        var window = ordered
            .Take(ordered.Count - 1)
            .TakeLast(baselineDays)
            .Select(p => p.Close)
            .ToList();

        if (window.Count == 0)
            throw new InvalidOperationException(
                $"Not enough Tiingo history to compute {baselineDays}-day baseline for {ticker}.");

        var baseline = window.Average();
        var deltaPct = baseline == 0m ? 0d : (double)((latest.Close - baseline) / baseline) * 100d;

        _logger.LogInformation(
            "Tiingo snapshot {Ticker}: current={Current:F2} baseline({Days}d)={Baseline:F2} delta={Delta:F2}%",
            ticker, latest.Close, baselineDays, baseline, deltaPct);

        return new TickerSnapshot(ticker, latest.Close, baseline, deltaPct, latest.Time);
    }

    private sealed class DailyBar
    {
        [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
        [JsonPropertyName("close")] public double Close { get; set; }
        [JsonPropertyName("adjClose")] public double AdjClose { get; set; }
    }
}
