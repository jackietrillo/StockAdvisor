namespace StockAlertAgent.Functions.Abstractions;

public interface IStockAlertOrchestrator
{
    Task RunAsync(CancellationToken ct = default);
}
