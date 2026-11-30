namespace Storage.Api.Lss;

internal interface IStorage : IDisposable
{
    IBucketStorage GetBucket(string bucketName);
    IBucketStorage GetOrCreateBucket(string bucketName, string? volumeKey);
    Task DeleteAll(CancellationToken token);
    Task ApplyRetentionPolicy(IReadOnlyDictionary<string, TimeSpan> ttlByBucket, CancellationToken token);
    Task ValidateAsync(CancellationToken token);
}
