using System.Security.Cryptography;
using Storage.Api.Lss;
using Storage.Api.Lss.Model;

namespace Storage.Tests;

public class BucketStorageTests
{
    private const string DataDir = @"D:\\Share\lss\hot";
    private const string BucketName = "test_bucket";

    [OneTimeSetUp]
    public void Setup()
    {
        if (Directory.Exists(DataDir))
            Directory.Delete(DataDir, true);
        Directory.CreateDirectory(DataDir);
    }

    [OneTimeTearDown]
    public void Cleanup()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        if (Directory.Exists(DataDir))
            Directory.Delete(DataDir, true);
    }

    [Test]
    public async Task GenericTest()
    {
        var locationList = new List<(DataLocation Location, string Hash)>();

        using (var ps0 = new BucketStorage(DataDir, BucketName, 100))
        {
            for (var i = 0; i < 100; i++)
            {
                var size = Random.Shared.Next(500_000, 5_000_000);
                var wData = new byte[size];
                Random.Shared.NextBytes(wData);
                var wHash = Convert.ToBase64String(SHA256.HashData(wData));
                var fileHeader = new FileHeader("test_file.tmp", "", size, DateTimeOffset.UtcNow);
                using var ms = new MemoryStream(wData);
                var location = await ps0.Write(fileHeader, ms, CancellationToken.None);
                locationList.Add((location, wHash));
            }
        }

        using (var ps2 = new BucketStorage(DataDir, BucketName, 100))
        {
            foreach (var (location, wHash) in locationList)
            {
                using var ms = new MemoryStream();
                await ps2.Read(location, _ => { }, ms, CancellationToken.None);
                var rData = ms.ToArray();
                var rHash = Convert.ToBase64String(SHA256.HashData(rData));
                Assert.That(rHash, Is.EqualTo(wHash));
            }
        }
    }
}
