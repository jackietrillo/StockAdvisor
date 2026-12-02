using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;

namespace StockAlertAgent.Functions.Functions;

public sealed class DailyStockAlertFunction
{
    private readonly IStockAlertOrchestrator _orchestrator;
    private readonly ILogger<DailyStockAlertFunction> _logger;

    public DailyStockAlertFunction(
        IStockAlertOrchestrator orchestrator,
        ILogger<DailyStockAlertFunction> logger)
    {
        _orchestrator = orchestrator;
        _logger = logger;
    }

    // 9:00 AM in the timezone configured via the WEBSITE_TIME_ZONE app setting
    // (Pacific Standard Time on Windows plans, America/Los_Angeles on Linux).
    // RunOnStartup=false so it doesn't fire on every deploy.
    [Function(nameof(DailyStockAlertFunction))]
    public async Task RunAsync(
        [TimerTrigger("0 0 9 * * *", RunOnStartup = false)] TimerInfo timer,
        CancellationToken ct)
    {
        _logger.LogInformation(
            "Daily stock alert run started at {StartUtc:u}. Next scheduled (UTC): {NextUtc:u}",
            DateTime.UtcNow, timer.ScheduleStatus?.Next);

        await _orchestrator.RunAsync(ct).ConfigureAwait(false);

        _logger.LogInformation("Daily stock alert run completed at {EndUtc:u}.", DateTime.UtcNow);
    }
}
