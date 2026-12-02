using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Fair value via Financial Modeling Prep's "stable" custom DCF endpoint:
/// <c>GET /stable/custom-discounted-cash-flow?symbol={ticker}&amp;apikey=...</c>.
/// FMP migrated their public DCF coverage to the <c>/stable/</c> namespace; the
/// legacy <c>/api/v3/discounted-cash-flow/{ticker}</c> path no longer returns data
/// on the free tier. The response is an array of yearly projection rows; the
/// <c>equityValuePerShare</c> field (the per-share intrinsic value) is identical
/// across rows, so we just read the first one.
/// </summary>
internal sealed class FmpFairValueService : IFairValueService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly IOptions<FmpOptions> _options;
    private readonly ILogger<FmpFairValueService> _logger;

    public FmpFairValueService(
        IHttpClientFactory httpFactory,
        IOptions<FmpOptions> options,
        ILogger<FmpFairValueService> logger)
    {
        _httpFactory = httpFactory;
        _options = options;
        _logger = logger;
    }

    public async Task<FairValue?> GetFairValueAsync(string ticker, CancellationToken ct = default)
    {
        var opts = _options.Value;
        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            _logger.LogDebug("FMP API key not configured; skipping fair value for {Ticker}.", ticker);
            return null;
        }

        var client = _httpFactory.CreateClient("fmp");
        var path = $"stable/custom-discounted-cash-flow" +
                   $"?symbol={Uri.EscapeDataString(ticker)}" +
                   $"&apikey={Uri.EscapeDataString(opts.ApiKey)}";

        try
        {
            var rows = await client.GetFromJsonAsync<List<DcfRow>>(path, ct).ConfigureAwait(false);
            var row = rows?.FirstOrDefault();
            if (row is null || row.EquityValuePerShare <= 0d)
            {
                _logger.LogInformation("FMP returned no DCF for {Ticker}.", ticker);
                return null;
            }

            _logger.LogInformation(
                "FMP DCF {Ticker}: equityValuePerShare={Eps:F2} provider_market={Market:F2} wacc={Wacc:F2}%",
                ticker, row.EquityValuePerShare, row.Price, row.Wacc);

            return new FairValue(
                Ticker: ticker,
                IntrinsicValue: (decimal)row.EquityValuePerShare,
                ProviderMarketPrice: row.Price > 0d ? (decimal)row.Price : null,
                AsOf: DateOnly.FromDateTime(DateTime.UtcNow),
                Source: "FMP DCF");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch FMP fair value for {Ticker}.", ticker);
            return null;
        }
    }

    /// <summary>
    /// One projection-year row from FMP's custom-DCF response. Most fields are
    /// per-year forecasts; <see cref="EquityValuePerShare"/>, <see cref="Price"/>,
    /// and <see cref="Wacc"/> are model-level outputs that repeat on every row.
    /// We only deserialize the handful of fields we use; <see cref="JsonSerializer"/>
    /// ignores the rest by default.
    /// </summary>
    private sealed class DcfRow
    {
        [JsonPropertyName("symbol")] public string Symbol { get; set; } = string.Empty;
        [JsonPropertyName("year")] public string Year { get; set; } = string.Empty;
        [JsonPropertyName("equityValuePerShare")] public double EquityValuePerShare { get; set; }
        [JsonPropertyName("price")] public double Price { get; set; }
        [JsonPropertyName("wacc")] public double Wacc { get; set; }
    }
}
