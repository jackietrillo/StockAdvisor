using System.Globalization;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Runs the "StockMoveAnalyst" agent (Microsoft Agent Framework over the OpenAI-compatible
/// GitHub Models endpoint). The agent is given only the price move; it decides which tools
/// to call (headlines, fair value, benchmark and peer price moves) before writing its
/// explanation. See <see cref="StockResearchTools"/>.
/// </summary>
internal sealed class AgentAnalysisService : IAnalysisService
{
    // InvariantCulture's currency symbol is "¤"; use en-US for any "C2" formatting.
    private static readonly CultureInfo Usd = CultureInfo.GetCultureInfo("en-US");

    private readonly AIAgent _agent;
    private readonly INewsService _news;
    private readonly IFairValueService _fairValue;
    private readonly IPriceService _prices;
    private readonly ILogger<AgentAnalysisService> _logger;

    public AgentAnalysisService(
        AIAgent agent,
        INewsService news,
        IFairValueService fairValue,
        IPriceService prices,
        ILogger<AgentAnalysisService> logger)
    {
        _agent = agent;
        _news = news;
        _fairValue = fairValue;
        _prices = prices;
        _logger = logger;
    }

    public async Task<TickerAnalysis> AnalyzeMoveAsync(
        TickerSnapshot snapshot,
        int baselineDays,
        CancellationToken ct = default)
    {
        var tools = new StockResearchTools(
            snapshot.Ticker, baselineDays, _news, _fairValue, _prices, _logger);

        try
        {
            var runOptions = new ChatClientAgentRunOptions(new ChatOptions { Tools = tools.AsTools() });
            var response = await _agent
                .RunAsync(BuildPrompt(snapshot, baselineDays), session: null, options: runOptions, cancellationToken: ct)
                .ConfigureAwait(false);

            _logger.LogInformation(
                "Agent analyzed {Ticker} using {ToolCount} tool call(s): {Calls}",
                snapshot.Ticker, tools.CallLog.Count, string.Join(", ", tools.CallLog));

            // The email always shows the subject's headlines and fair value. If the agent
            // decided it didn't need one of them, fetch it so the digest stays complete.
            var headlines = tools.SubjectHeadlines.Count > 0
                ? tools.SubjectHeadlines
                : await _news.GetHeadlinesAsync(snapshot.Ticker, maxItems: 5, ct).ConfigureAwait(false);
            var fairValue = tools.SubjectFairValue
                ?? await _fairValue.GetFairValueAsync(snapshot.Ticker, ct).ConfigureAwait(false);

            return new TickerAnalysis(snapshot, headlines, fairValue, response.Text.Trim());
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex,
                "Agent analysis failed for {Ticker}; falling back to raw delta description.",
                snapshot.Ticker);

            var headlinesTask = _news.GetHeadlinesAsync(snapshot.Ticker, maxItems: 5, ct);
            var fairValueTask = _fairValue.GetFairValueAsync(snapshot.Ticker, ct);
            await Task.WhenAll(headlinesTask, fairValueTask).ConfigureAwait(false);

            var direction = snapshot.DeltaPercent >= 0 ? "up" : "down";
            var summary =
                $"{snapshot.Ticker} is {direction} {Math.Abs(snapshot.DeltaPercent):F2}% vs its " +
                $"{snapshot.BaselineAverage.ToString("C2", Usd)} baseline. AI summary unavailable: {ex.Message}";

            return new TickerAnalysis(snapshot, await headlinesTask, await fairValueTask, summary);
        }
    }

    private static string BuildPrompt(TickerSnapshot s, int baselineDays)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("A stock on the watch list just crossed its alert threshold.");
        sb.Append("Ticker: ").AppendLine(s.Ticker);
        sb.Append("Current price: ").AppendLine(s.CurrentPrice.ToString("C2", Usd));
        sb.Append("Baseline (").Append(baselineDays).Append("-day rolling avg): ")
          .AppendLine(s.BaselineAverage.ToString("C2", Usd));
        sb.Append("Move vs baseline: ").AppendFormat(ci, "{0:+0.00;-0.00}%", s.DeltaPercent).AppendLine();
        sb.Append("As of (UTC): ").AppendLine(s.AsOfUtc.ToString("u", ci));
        sb.AppendLine();
        sb.AppendLine("Investigate why it moved, then write your analysis.");
        return sb.ToString();
    }
}
