using Microsoft.Extensions.Options;
using Storage.Api.DataAccess;
using Storage.Api.Lss;
using Storage.Api.Lss.Model;
using Storage.Api.Options;
using Storage.Api.Internal;

namespace Storage.Api.Services;

internal class PolicyService(
    ILogger<PolicyService> logger,
    IOptions<StorageOptions> options,
    IServiceScopeFactory scopeFactory,
    INodeStorage nodeStorage) : BackgroundService
{
    private readonly StorageOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using var activity = StorageTelemetry.Activity.StartActivity()
                ?.WithDisplayName($"Применение политики хранения");

            try
            {
                await ApplyPolicyAsync(token);
                activity?.AddEvent($"Политика применена");
            }
            catch (Exception ex)
            {
                activity?.SetError(ex);
                logger.LogError(ex, "Ошибка применения политики: {Message}", ex.Message);
            }
            finally
            {
                await Task.Delay(_options.PolicyInterval, token);
            }
        }
    }

    private async Task ApplyPolicyAsync(CancellationToken token)
    {
        // Физически удаляется после истечения срока хранения в холодном хранилище.
        using var scope = scopeFactory.CreateScope();
        var clusterDataAccess = scope.ServiceProvider.GetRequiredService<IClusterDataAccess>();
        var buckets = await clusterDataAccess.GetBucketsAsync(token);
        var policyMap = buckets.ToDictionary(x => x.BucketName, x => new RetentionPolicy(x.Ttl));
        await nodeStorage.ApplyRetentionPolicy(x => policyMap[x], token);
    }
}