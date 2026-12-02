using System.Diagnostics;
using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using StockAlertAgent.Functions.Abstractions;

namespace StockAlertAgent.Functions.Functions;

/// <summary>
/// On-demand trigger that runs the same orchestrator as the daily timer.
/// Useful for verifying secrets, prompt quality, and email delivery without
/// waiting for 9 AM PST.
///
/// Auth = Function key. Locally, hit:
///   GET  http://localhost:7071/api/run-now
///   POST http://localhost:7071/api/run-now
/// In Azure you must pass <c>?code=&lt;function key&gt;</c> from the portal.
/// </summary>
public sealed class RunNowFunction
{
    private readonly IStockAlertOrchestrator _orchestrator;
    private readonly ILogger<RunNowFunction> _logger;

    public RunNowFunction(IStockAlertOrchestrator orchestrator, ILogger<RunNowFunction> logger)
    {
        _orchestrator = orchestrator;
        _logger = logger;
    }

    [Function(nameof(RunNowFunction))]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "get", "post", Route = "run-now")] HttpRequestData req,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("Manual run-now triggered at {StartUtc:u}.", DateTime.UtcNow);

        try
        {
            await _orchestrator.RunAsync(ct).ConfigureAwait(false);

            var ok = req.CreateResponse(HttpStatusCode.OK);
            await ok.WriteStringAsync(
                $"Run completed in {sw.Elapsed.TotalSeconds:F1}s. Check the email inbox and the function logs for details.",
                ct).ConfigureAwait(false);
            return ok;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Manual run-now failed after {Elapsed}.", sw.Elapsed);
            var err = req.CreateResponse(HttpStatusCode.InternalServerError);
            await err.WriteStringAsync($"Run failed after {sw.Elapsed.TotalSeconds:F1}s: {ex.Message}", ct)
                .ConfigureAwait(false);
            return err;
        }
    }
}
