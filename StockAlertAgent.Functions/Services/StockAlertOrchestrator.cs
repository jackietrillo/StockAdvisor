using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Daily run logic, structured to scale to many subscribers cheaply.
///
/// Two-phase cache (preserves the dedupe benefit despite per-subscriber thresholds):
///   Phase 1: fetch <see cref="TickerSnapshot"/> for every unique ticker across all
///            subscribers (cheap, just price math).
///   Phase 2: for each ticker, if ANY subscriber's threshold would trigger on its snapshot,
///            do the expensive work (news + AI summary) ONCE and cache as
///            <see cref="TickerAnalysis"/>.
///   Phase 3: fan out one digest per subscriber, filtering the cache by that subscriber's
///            ticker list and their own threshold.
/// </summary>
internal sealed class StockAlertOrchestrator : IStockAlertOrchestrator
{
    private readonly ISettingsRepository _settings;
    private readonly IPriceService _prices;
    private readonly INewsService _news;
    private readonly IFairValueService _fairValue;
    private readonly IAnalysisService _analysis;
    private readonly IEmailService _email;
    private readonly ILogger<StockAlertOrchestrator> _logger;

    public StockAlertOrchestrator(
        ISettingsRepository settings,
        IPriceService prices,
        INewsService news,
        IFairValueService fairValue,
        IAnalysisService analysis,
        IEmailService email,
        ILogger<StockAlertOrchestrator> logger)
    {
        _settings = settings;
        _prices = prices;
        _news = news;
        _fairValue = fairValue;
        _analysis = analysis;
        _email = email;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        var opts = await _settings.GetAsync(ct).ConfigureAwait(false);

        if (opts.Subscribers.Count == 0)
        {
            _logger.LogWarning("No subscribers configured. Nothing to do.");
            return;
        }

        var allTickers = opts.Subscribers
            .SelectMany(s => s.Tickers)
            .Select(t => t.Trim().ToUpperInvariant())
            .Where(t => t.Length > 0)
            .Distinct()
            .ToList();

        _logger.LogInformation(
            "Run starting: {SubscriberCount} subscriber(s), {TickerCount} unique ticker(s), baseline={BaselineDays}d.",
            opts.Subscribers.Count, allTickers.Count, opts.BaselineDays);

        var snapshots = await BuildSnapshotsAsync(allTickers, opts.BaselineDays, ct).ConfigureAwait(false);

        var analyses = await BuildAnalysesAsync(snapshots, opts.Subscribers, ct).ConfigureAwait(false);

        foreach (var sub in opts.Subscribers)
        {
            await SendForSubscriberAsync(sub, analyses, ct).ConfigureAwait(false);
        }
    }

    private async Task<Dictionary<string, TickerSnapshot>> BuildSnapshotsAsync(
        IReadOnlyList<string> tickers, int baselineDays, CancellationToken ct)
    {
        var tasks = tickers.Select(async t =>
        {
            try
            {
                var snap = await _prices.GetSnapshotAsync(t, baselineDays, ct).ConfigureAwait(false);
                return ((string Ticker, TickerSnapshot? Snap))(t, snap);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to fetch snapshot for {Ticker}; it will be omitted.", t);
                return (t, null);
            }
        });

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var dict = new Dictionary<string, TickerSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var (ticker, snap) in results)
        {
            if (snap is not null) dict[ticker] = snap;
        }
        return dict;
    }

    private async Task<Dictionary<string, TickerAnalysis>> BuildAnalysesAsync(
        IReadOnlyDictionary<string, TickerSnapshot> snapshots,
        IReadOnlyList<Subscriber> subscribers,
        CancellationToken ct)
    {
        // A ticker is "interesting" if at least one subscriber that watches it has a
        // threshold that triggers on its snapshot. Anything not interesting skips news + AI.
        var tickersOfInterest = snapshots
            .Where(kv => subscribers.Any(s =>
                s.ThresholdPercent.HasValue &&
                s.Tickers.Any(t => string.Equals(t.Trim(), kv.Key, StringComparison.OrdinalIgnoreCase)) &&
                kv.Value.MeetsThreshold(s.ThresholdPercent.Value)))
            .Select(kv => kv.Value)
            .ToList();

        if (tickersOfInterest.Count == 0)
        {
            _logger.LogInformation("No tickers exceeded any subscriber threshold. No news/AI calls made.");
            return new Dictionary<string, TickerAnalysis>(StringComparer.OrdinalIgnoreCase);
        }

        _logger.LogInformation(
            "{Count} ticker(s) of interest; fetching news + AI summaries.", tickersOfInterest.Count);

        var tasks = tickersOfInterest.Select(snapshot => AnalyzeOneAsync(snapshot, ct));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var dict = new Dictionary<string, TickerAnalysis>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in results)
        {
            if (result is not null)
                dict[result.Snapshot.Ticker] = result;
        }
        return dict;
    }

    private async Task<TickerAnalysis?> AnalyzeOneAsync(TickerSnapshot snapshot, CancellationToken ct)
    {
        try
        {
            // Headlines and fair value are independent network calls -- run them in parallel
            // so the per-ticker latency is dominated by the slower of the two, not the sum.
            var headlinesTask = _news.GetHeadlinesAsync(snapshot.Ticker, maxItems: 5, ct);
            var fairValueTask = _fairValue.GetFairValueAsync(snapshot.Ticker, ct);
            await Task.WhenAll(headlinesTask, fairValueTask).ConfigureAwait(false);

            var headlines = await headlinesTask.ConfigureAwait(false);
            var fairValue = await fairValueTask.ConfigureAwait(false);

            var summary = await _analysis
                .SummarizeMoveAsync(snapshot, headlines, fairValue, ct)
                .ConfigureAwait(false);
            return new TickerAnalysis(snapshot, headlines, fairValue, summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed news/AI step for {Ticker}; it will be omitted from digests.", snapshot.Ticker);
            return null;
        }
    }

    private async Task SendForSubscriberAsync(
        Subscriber sub,
        IReadOnlyDictionary<string, TickerAnalysis> analyses,
        CancellationToken ct)
    {
        if (!sub.ThresholdPercent.HasValue)
        {
            _logger.LogWarning("Subscriber {Name} has no ThresholdPercent; skipping.", sub.Name);
            return;
        }

        var movers = sub.Tickers
            .Select(t => t.Trim().ToUpperInvariant())
            .Where(t => analyses.ContainsKey(t))
            .Select(t => analyses[t])
            .Where(a => a.Snapshot.MeetsThreshold(sub.ThresholdPercent.Value))
            .OrderByDescending(a => Math.Abs(a.Snapshot.DeltaPercent))
            .ToList();

        var digest = new AlertDigest(sub, movers, DateTimeOffset.UtcNow);

        if (!digest.HasAnyAlerts)
        {
            _logger.LogInformation(
                "No movers for {Subscriber} (threshold {Threshold}%); not sending an email.",
                sub.Name, sub.ThresholdPercent.Value);
            return;
        }

        try
        {
            await _email.SendDigestAsync(digest, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send digest to {Subscriber} ({Recipient}).", sub.Name, sub.RecipientEmail);
        }
    }
}
