using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Abstractions;

public interface IEmailService
{
    Task SendDigestAsync(AlertDigest digest, CancellationToken ct = default);
}
