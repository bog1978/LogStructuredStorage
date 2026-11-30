using LinqToDB;
using LinqToDB.Async;
using Model = Storage.Cluster.DataAccess.Model;

namespace Storage.Api.DataAccess;

internal class ClusterDataAccess(Model.ClusterConnection clusterConnection) : IClusterDataAccess
{
    public async Task<Model.Bucket> CreateBucketAsync(
        string bucketName,
        TimeSpan ttl,
        string? dataPathKey,
        CancellationToken token) =>
        await clusterConnection.Buckets
            .Where(x => x.BucketName == bucketName)
            .SingleOrDefaultAsync(token) ??
        await clusterConnection.Buckets
            .Value(x => x.BucketName, bucketName)
            .Value(x => x.Ttl, ttl)
            .Value(x => x.DataPathKey, dataPathKey)
            .InsertWithOutputAsync(token);

    public async Task<Model.Bucket?> GetBucketAsync(
        string bucketName,
        CancellationToken token) =>
        await clusterConnection.Buckets
            .Where(x => x.BucketName == bucketName)
            .SingleOrDefaultAsync(token);

    public async Task<IReadOnlyList<Model.Bucket>> GetBucketsAsync(
        CancellationToken token) =>
        await clusterConnection.Buckets
            .ToListAsync(token);

    public async Task<Model.Bucket?> UpdateBucketAsync(
        string bucketName,
        TimeSpan? ttl,
        CancellationToken token)
    {
        var updatedList = await clusterConnection.Buckets
            .Where(x => x.BucketName == bucketName)
            .AsUpdatable()
            .SetIf(ttl != null, x => x.Ttl, () => ttl)
            .UpdateWithOutputAsync((del, ins) => ins)
            .ToListAsync(token);
        return updatedList.SingleOrDefault();
    }
}
