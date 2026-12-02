using Microsoft.Extensions.Options;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

internal sealed class ConfigSettingsRepository : ISettingsRepository
{
    private readonly IOptionsMonitor<StockAlertOptions> _options;

    public ConfigSettingsRepository(IOptionsMonitor<StockAlertOptions> options)
    {
        _options = options;
    }

    public Task<StockAlertOptions> GetAsync(CancellationToken ct = default)
        => Task.FromResult(_options.CurrentValue);
}
