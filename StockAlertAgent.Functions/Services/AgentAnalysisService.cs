using System.Globalization;
using System.Text;
using Microsoft.Agents.AI;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

/// <summary>
/// Wraps a Microsoft Agent Framework <see cref="AIAgent"/> backed by the GitHub Models endpoint
/// (which is OpenAI-compatible, so we use Microsoft.Agents.AI.OpenAI).
/// </summary>
internal sealed class AgentAnalysisService : IAnalysisService
{
    private readonly AIAgent _agent;
    private readonly ILogger<AgentAnalysisService> _logger;

    public AgentAnalysisService(AIAgent agent, ILogger<AgentAnalysisService> logger)
    {
        _agent = agent;
        _logger = logger;
    }

    public async Task<string> SummarizeMoveAsync(
        TickerSnapshot snapshot,
        IReadOnlyList<NewsHeadline> headlines,
        FairValue? fairValue,
        CancellationToken ct = default)
    {
        var prompt = BuildPrompt(snapshot, headlines, fairValue);

        try
        {
            var response = await _agent.RunAsync(prompt, cancellationToken: ct).ConfigureAwait(false);
            return response.Text.Trim();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Agent analysis failed for {Ticker}; falling back to raw delta description.",
                snapshot.Ticker);
            return $"{snapshot.Ticker} is up {snapshot.DeltaPercent:F2}% vs its " +
                   $"{snapshot.BaselineAverage:C2} baseline. AI summary unavailable: {ex.Message}";
        }
    }

    // InvariantCulture's currency symbol is "\u00A4"; use en-US for any "C2" formatting.
    private static readonly CultureInfo Usd = CultureInfo.GetCultureInfo("en-US");

    private static string BuildPrompt(
        TickerSnapshot s,
        IReadOnlyList<NewsHeadline> headlines,
        FairValue? fairValue)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("Ticker: ").AppendLine(s.Ticker);
        sb.Append("Current price: ").AppendLine(s.CurrentPrice.ToString("C2", Usd));
        sb.Append("Baseline (rolling avg): ").AppendLine(s.BaselineAverage.ToString("C2", Usd));
        sb.Append("Move vs baseline: ").AppendFormat(ci, "{0:F2}%", s.DeltaPercent).AppendLine();
        sb.Append("As of (UTC): ").AppendLine(s.AsOfUtc.ToString("u", ci));

        if (fairValue is not null)
        {
            sb.Append("Model fair value (").Append(fairValue.Source).Append("): ")
              .Append(fairValue.IntrinsicValue.ToString("C2", Usd));
            var premium = fairValue.PremiumPercentVs(s.CurrentPrice);
            if (premium.HasValue)
            {
                sb.Append(" (current is ")
                  .AppendFormat(ci, "{0:+0.00;-0.00}%", premium.Value)
                  .Append(' ')
                  .Append(premium.Value >= 0 ? "premium" : "discount")
                  .Append(" to fair value)");
            }
            sb.AppendLine();
            sb.Append("Fair-value as of: ").AppendLine(fairValue.AsOf.ToString("yyyy-MM-dd", ci));
        }

        sb.AppendLine();
        if (headlines.Count == 0)
        {
            sb.AppendLine("No recent headlines available.");
        }
        else
        {
            sb.AppendLine("Recent headlines:");
            for (int i = 0; i < headlines.Count; i++)
            {
                sb.Append(i + 1).Append(". ").AppendLine(headlines[i].Title);
            }
        }
        sb.AppendLine();
        sb.AppendLine("In 2-4 sentences, explain plausible drivers of this move using only the headlines and price context above. If a fair value is provided, briefly note whether the current price is at a premium or discount to it (model output, not a recommendation). End with 'Confidence: low|medium|high' based on how directly the headlines explain the move.");
        return sb.ToString();
    }
}
