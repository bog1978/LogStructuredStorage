using Storage.Api.Lss.Model;

namespace Storage.Api.Lss;

internal static class StorageExt
{
    extension(IStorage storage)
    {
        public Task Read(DataLocation location,
            Action<FileHeader> headerCallback,
            Stream outStream,
            CancellationToken token) =>
            storage
                .GetBucket(location.BucketName)
                .Read(location, headerCallback, outStream, token);

        public Task<DataLocation> Write(string bucketName,
            FileHeader fileHeader,
            Stream data,
            CancellationToken token) =>
            storage
                .GetOrCreateBucket(bucketName)
                .Write(fileHeader, data, token);
    }
}
