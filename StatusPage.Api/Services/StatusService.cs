using StatusPage.Api.Models;

namespace StatusPage.Api.Services;

public interface IStatusService
{
    Task<List<ServiceStatus>> GetStatusAsync();
}

public class StatusService : IStatusService
{
    private readonly DownstreamClient _client;
    private readonly CacheService _cache;
    private readonly TimeSpan _perServiceTtl;
    private readonly TimeSpan _allStatusTtl;

    public StatusService(DownstreamClient client, CacheService cache, IConfiguration config)
    {
        _client = client;
        _cache = cache;
        _perServiceTtl = TimeSpan.FromSeconds(config.GetValue<int>("Cache:PerServiceTtlSeconds"));
        _allStatusTtl = TimeSpan.FromSeconds(config.GetValue<int>("Cache:AllStatusTtlSeconds"));
    }

    public async Task<List<ServiceStatus>> GetStatusAsync()
    {
        var allStatus = await _cache.GetOrCreateAsync(
            "AllStatus",
            async () =>
            {
                var invoicesTask = _cache.GetOrCreateAsync("Invoices", () => _client.CheckServiceAsync("Invoices"), _perServiceTtl);
                var contractsTask = _cache.GetOrCreateAsync("Contracts", () => _client.CheckServiceAsync("Contracts"), _perServiceTtl);
                var customerTask = _cache.GetOrCreateAsync("Customer", () => _client.CheckServiceAsync("Customer"), _perServiceTtl);

                await Task.WhenAll(invoicesTask, contractsTask, customerTask);

                return new List<ServiceStatus>
                {
                    await invoicesTask,
                    await contractsTask,
                    await customerTask
                };
            },
            _allStatusTtl
        );

        return allStatus;
    }
}
