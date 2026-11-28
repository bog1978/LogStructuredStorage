using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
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
    private bool _disposed;

    private readonly ConcurrentDictionary<string, BucketStorage> _bucketMap = new();

    public Storage(IOptions<StorageOptions> options)
    {
        _options = options.Value;
        LoadBuckets();
    }

    public IBucketStorage GetBucket(string bucketName)
    {
        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(bucketName);
        return _bucketMap.TryGetValue(normalizedBucketName, out var bucketStorage)
            ? bucketStorage
            : throw new BucketNotFoundException(bucketName);
    }

    public IBucketStorage GetOrCreateBucket(string bucketName)
    {
        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(bucketName);
        return _bucketMap.GetOrAdd(normalizedBucketName,
            key => new BucketStorage(_options.DataPath, key, _options.PartSizeMb));
    }

    public async Task DeleteAll(CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Удаление всех данных хранилища {_options.DataPath}");

        foreach (var bucketStorage in _bucketMap.Values)
            await bucketStorage.DeleteAll(token);
        _bucketMap.Clear();
        activity?.AddEvent($"Удалены данные всех корзин");
    }

    public async Task ApplyRetentionPolicy(IReadOnlyDictionary<string, TimeSpan> ttlByBucket, CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Применение политики хранения к хранилищу {_options.DataPath}");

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

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var bucketStorage in _bucketMap.Values)
            bucketStorage.Dispose();
    }

    private void LoadBuckets()
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Загрузка корзин из {_options.DataPath}");

        if (!Directory.Exists(_options.DataPath))
            Directory.CreateDirectory(_options.DataPath);
        var bucketDirs = Directory.EnumerateDirectories(_options.DataPath);
        var count = 0;
        foreach (var bucketDir in bucketDirs)
        {
            var bucketName = Path.GetFileName(bucketDir);
            var bucketStorage = new BucketStorage(_options.DataPath, bucketName, _options.PartSizeMb);
            if (!_bucketMap.TryAdd(bucketName, bucketStorage))
                throw new InvalidOperationException($"Корзина {bucketName} уже существует");
            count++;
        }
        activity?.AddEvent($"Загружено {count} корзин");
    }
}
