using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Storage.Api.DataAccess;
using Storage.Api.Exceptions;
using Storage.Api.Internal;
using Storage.Api.Options;
using Storage.Api.Validation;

namespace Storage.Api.Lss;

/// <summary>
/// Все корзины хранилища в одном процессе: кэш <see cref="BucketStorage"/> и применение политики хранения.
/// </summary>
internal sealed class Storage : IStorage
{
    private readonly StorageOptions _options;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Storage> _logger;
    private readonly Dictionary<string, string> _volumePaths;
    private bool _disposed;

    private readonly ConcurrentDictionary<string, BucketStorage> _bucketMap = new();

    public Storage(IOptions<StorageOptions> options, IServiceScopeFactory scopeFactory, ILogger<Storage> logger)
    {
        _options = options.Value;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _volumePaths = _options.GetEffectiveVolumes();
        LoadBuckets();
    }

    public IBucketStorage GetBucket(string bucketName)
    {
        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(bucketName);
        return _bucketMap.TryGetValue(normalizedBucketName, out var bucketStorage)
            ? bucketStorage
            : throw new BucketNotFoundException(bucketName);
    }

    public IBucketStorage GetOrCreateBucket(string bucketName, string? volumeKey)
    {
        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(bucketName);
        var resolvedKey = ResolveVolumeKey(volumeKey);
        
        if (!_volumePaths.TryGetValue(resolvedKey, out var dataPath))
            throw new InvalidVolumeKeyException(resolvedKey);

        return _bucketMap.GetOrAdd(normalizedBucketName,
            name => new BucketStorage(dataPath, name, _options.PartSizeMb));
    }

    public async Task DeleteAll(CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Удаление всех данных хранилища");

        foreach (var bucketStorage in _bucketMap.Values)
            await bucketStorage.DeleteAll(token);
        _bucketMap.Clear();
        activity?.AddEvent($"Удалены данные всех корзин");
    }

    public async Task ApplyRetentionPolicy(IReadOnlyDictionary<string, TimeSpan> ttlByBucket, CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Применение политики хранения к хранилищу");

        var count = 0;
        foreach (var bucketStorage in _bucketMap.Values)
        {
            // Каталог на диске может остаться без записи в БД — такую корзину не трогаем.
            if (!ttlByBucket.TryGetValue(bucketStorage.Name, out var ttl))
                continue;
            await bucketStorage.ApplyRetentionPolicy(ttl, token);
            count++;
        }
        activity?.AddEvent($"Политика применена к {count} корзинам");
    }

    public async Task ValidateAsync(CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Проверка соответствия корзин и дисков");

        using var scope = _scopeFactory.CreateScope();
        var dataAccess = scope.ServiceProvider.GetRequiredService<IClusterDataAccess>();
        var buckets = await dataAccess.GetBucketsAsync(token);

        var missingOnDisk = 0;
        foreach (var dbBucket in buckets)
        {
            var key = ResolveVolumeKey(dbBucket.DataPathKey);
            if (!_volumePaths.TryGetValue(key, out var path))
            {
                var msg = $"Том '{key}' отсутствует в конфигурации для корзины '{dbBucket.BucketName}'.";
                activity?.SetError(new InvalidOperationException(msg));
                throw new InvalidOperationException(msg);
            }
            
            var bucketDir = Path.Combine(path, dbBucket.BucketName);
            if (!Directory.Exists(bucketDir))
                missingOnDisk++;
        }

        if (missingOnDisk > 0)
            _logger.LogWarning(
                "Корзины отсутствуют на диске при запуске (будут созданы при первой записи): {Count}",
                missingOnDisk);

        activity?.AddEvent($"Проверено {buckets.Count} корзин, отсутствует на диске: {missingOnDisk}");
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var bucketStorage in _bucketMap.Values)
            bucketStorage.Dispose();
    }

    private string ResolveVolumeKey(string? volumeKey) =>
        string.IsNullOrWhiteSpace(volumeKey) ? _options.DefaultVolume : volumeKey;

    private void LoadBuckets()
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Загрузка корзин из томов");

        var count = 0;
        foreach (var (key, dataPath) in _volumePaths)
        {
            if (!Directory.Exists(dataPath))
                continue;

            foreach (var bucketDir in Directory.EnumerateDirectories(dataPath))
            {
                var bucketName = Path.GetFileName(bucketDir);
                var bucketStorage = new BucketStorage(dataPath, bucketName, _options.PartSizeMb);
                if (!_bucketMap.TryAdd(bucketName, bucketStorage))
                    throw new InvalidOperationException($"Корзина {bucketName} уже существует");
                count++;
            }
        }
        activity?.AddEvent($"Загружено {count} корзин из {_volumePaths.Count} томов");
    }
}
