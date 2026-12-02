using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface INewsService
{
    Task<IReadOnlyList<NewsHeadline>> GetHeadlinesAsync(string ticker, int maxItems, CancellationToken ct = default);
}
