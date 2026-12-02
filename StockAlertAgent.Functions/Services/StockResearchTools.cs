using System.ComponentModel;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// The tools the analyst agent can call while investigating one ticker's move.
/// A new instance is created per analysis so it can record what the agent looked up
/// (the email digest shows the subject ticker's headlines and fair value) and enforce
/// a per-analysis tool-call budget to keep cost and latency bounded.
/// </summary>
internal sealed partial class StockResearchTools
{
    private const int MaxToolCalls = 8;
    private const int MaxHeadlines = 10;

    private readonly string _subjectTicker;
    private readonly int _baselineDays;
    private readonly INewsService _news;
    private readonly IFairValueService _fairValue;
    private readonly IPriceService _prices;
    private readonly ILogger _logger;
    private int _callCount;

    public StockResearchTools(
        string subjectTicker,
        int baselineDays,
        INewsService news,
        IFairValueService fairValue,
        IPriceService prices,
        ILogger logger)
    {
        _subjectTicker = subjectTicker;
        _baselineDays = baselineDays;
        _news = news;
        _fairValue = fairValue;
        _prices = prices;
        _logger = logger;
    }

    /// <summary>Headlines the agent fetched for the subject ticker (shown in the email).</summary>
    public IReadOnlyList<NewsHeadline> SubjectHeadlines { get; private set; } = Array.Empty<NewsHeadline>();

    /// <summary>Fair value the agent fetched for the subject ticker (shown in the email).</summary>
    public FairValue? SubjectFairValue { get; private set; }

    /// <summary>Names of the tools the agent called, in order, for logging.</summary>
    public List<string> CallLog { get; } = new();

    public IList<AITool> AsTools() =>
    [
        AIFunctionFactory.Create(GetRecentHeadlinesAsync, "get_recent_headlines"),
        AIFunctionFactory.Create(GetFairValueAsync, "get_fair_value"),
        AIFunctionFactory.Create(GetPriceMoveAsync, "get_price_move"),
    ];

    [Description("Get the most recent news headlines for a stock ticker. Use this to find company-specific drivers of a price move.")]
    private async Task<object> GetRecentHeadlinesAsync(
        [Description("Stock ticker symbol, for example MSFT.")] string ticker,
        [Description("How many headlines to return, 1 to 10. Default 5.")] int maxItems = 5,
        CancellationToken ct = default)
    {
        if (!TryBeginCall("get_recent_headlines", ticker, out var symbol, out var error)) return error;

        var headlines = await _news
            .GetHeadlinesAsync(symbol, Math.Clamp(maxItems, 1, MaxHeadlines), ct)
            .ConfigureAwait(false);

        if (IsSubject(symbol)) SubjectHeadlines = headlines;

        return headlines.Count == 0
            ? new { ticker = symbol, headlines = Array.Empty<object>(), note = "No recent headlines found." }
            : new
            {
                ticker = symbol,
                headlines = headlines.Select(h => new { title = h.Title, published = h.PublishedUtc?.ToString("u") }),
            };
    }

    [Description("Get a model-derived intrinsic (fair) value for a ticker from a discounted cash flow model, and how far the current price is above or below it. This is model output, not an analyst price target.")]
    private async Task<object> GetFairValueAsync(
        [Description("Stock ticker symbol, for example MSFT.")] string ticker,
        CancellationToken ct = default)
    {
        if (!TryBeginCall("get_fair_value", ticker, out var symbol, out var error)) return error;

        var fairValue = await _fairValue.GetFairValueAsync(symbol, ct).ConfigureAwait(false);
        if (fairValue is null)
            return new { ticker = symbol, available = false, note = "No fair value available for this ticker." };

        if (IsSubject(symbol)) SubjectFairValue = fairValue;

        return new
        {
            ticker = symbol,
            available = true,
            source = fairValue.Source,
            intrinsicValue = fairValue.IntrinsicValue,
            providerMarketPrice = fairValue.ProviderMarketPrice,
            asOf = fairValue.AsOf.ToString("yyyy-MM-dd"),
        };
    }

    [Description("Get the latest price of any ticker and its percent move versus its recent rolling average. Use this on a market index ETF (SPY, QQQ), a sector ETF, or a peer company to tell whether a move is stock-specific or market-wide.")]
    private async Task<object> GetPriceMoveAsync(
        [Description("Ticker symbol, for example SPY, QQQ, XLK, or a peer like AMD.")] string ticker,
        CancellationToken ct = default)
    {
        if (!TryBeginCall("get_price_move", ticker, out var symbol, out var error)) return error;

        try
        {
            var snap = await _prices.GetSnapshotAsync(symbol, _baselineDays, ct).ConfigureAwait(false);
            return new
            {
                ticker = symbol,
                currentPrice = snap.CurrentPrice,
                baselineAverage = snap.BaselineAverage,
                baselineDays = _baselineDays,
                movePercent = Math.Round(snap.DeltaPercent, 2),
                asOfUtc = snap.AsOfUtc.ToString("u"),
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "get_price_move failed for {Ticker}.", symbol);
            return new { ticker = symbol, error = "Price data unavailable for this ticker." };
        }
    }

    private bool TryBeginCall(string tool, string rawTicker, out string symbol, out object error)
    {
        symbol = (rawTicker ?? string.Empty).Trim().ToUpperInvariant();
        error = new { };

        if (Interlocked.Increment(ref _callCount) > MaxToolCalls)
        {
            error = new { error = $"Tool budget of {MaxToolCalls} calls reached. Write your analysis with the data you have." };
            return false;
        }

        if (!TickerPattern().IsMatch(symbol))
        {
            error = new { error = $"'{rawTicker}' is not a valid ticker symbol." };
            return false;
        }

        lock (CallLog) CallLog.Add($"{tool}({symbol})");
        _logger.LogInformation("Agent tool call for {Subject}: {Tool}({Ticker})", _subjectTicker, tool, symbol);
        return true;
    }

    private bool IsSubject(string symbol) =>
        string.Equals(symbol, _subjectTicker, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^[A-Z0-9.^-]{1,10}$")]
    private static partial Regex TickerPattern();
}
