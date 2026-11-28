using System.Globalization;
using Microsoft.Extensions.Logging;
using Refit;
using Storage.Client;

internal class Worker(ILogger<Worker> logger, IStorageApi client)
{
    public async Task DoWork()
    {
        try
        {
            var bucketCreateDto = new BucketCreateDto
            {
                BucketId = "test-bucket",
                Ttl = "00:01:00",
            };

            var bucket = await client.CreateBucketAsync(bucketCreateDto);
            
            var now = DateTimeOffset.Now.ToString("HHmmss", CultureInfo.InvariantCulture);

            for (var i = 0; i < 100; i++)
            {
                var fileName = $"file_{now}_{i}.dat";
                var size = Random.Shared.Next(1024 * 1024 / 4, 1024 * 1024 * 4);
                var data = new byte[size];
                Random.Shared.NextBytes(data);
                using var stream = new MemoryStream(data);
                var file = await client.UploadFileAsync("test-bucket", new StreamPart(stream, fileName));
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error uploading file: {Message}", ex.Message);
        }
    }
}