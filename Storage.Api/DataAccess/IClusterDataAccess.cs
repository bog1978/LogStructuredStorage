using Model = Storage.Cluster.DataAccess.Model;

namespace Storage.Api.DataAccess;

internal interface IClusterDataAccess
{
    Task<Model.Bucket> CreateBucketAsync(
        string bucketName,
        TimeSpan ttl,
        string? dataPathKey,
        CancellationToken token);

    Task<Model.Bucket?> GetBucketAsync(
        string bucketName,
        CancellationToken token);

    Task<IReadOnlyList<Model.Bucket>> GetBucketsAsync(
        CancellationToken token);

    Task<Model.Bucket?> UpdateBucketAsync(
        string bucketName,
        TimeSpan? ttl,
        CancellationToken token);
}