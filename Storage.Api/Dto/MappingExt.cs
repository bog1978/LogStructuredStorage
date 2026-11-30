using Model = Storage.Cluster.DataAccess.Model;

namespace Storage.Api.Dto;

internal static class MappingExt
{
    extension(Model.Bucket bucket)
    {
        public BucketDto ToDto() => new(
            bucket.BucketName,
            bucket.Ttl,
            bucket.DataPathKey);
    }

    public static string GetFileKey(string bucketName, int partNumber, int fileIndex) =>
        $"{bucketName}:{partNumber}:{fileIndex}";
}
