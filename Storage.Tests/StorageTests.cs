using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Storage.Api;
using Storage.Api.Lss;
using Storage.Api.Lss.Model;
using Storage.Api.Options;

namespace Storage.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly IHost _host;
    private readonly string _defaultVolume;

    private readonly string[] _bucketNames =
    [
        "test_bucket_1",
        "test_bucket_2",
        "test_bucket_3",
        "test_bucket_4"
    ];

    public StorageTests()
    {
        var builder = Host.CreateApplicationBuilder();

        // Каталоги данных чистим до создания хранилища: оно читает разделы в конструкторе.
        var options = builder.Configuration
            .GetSection(StorageOptions.SectionName)
            .Get<StorageOptions>();
        _defaultVolume = options?.DefaultVolume ?? "default";
        if (options != null)
        {
            foreach (var dataPath in options.GetEffectiveVolumes().Values)
                if (!string.IsNullOrWhiteSpace(dataPath) && Directory.Exists(dataPath))
                    Directory.Delete(dataPath, true);
        }

        var services = builder.Services;
        services.AddCluster(builder.Configuration);
        _host = builder.Build();
    }

    [OneTimeSetUp]
    public async Task Setup()
    {
        var storage = _host.Services.GetRequiredService<IStorage>();
        await storage.DeleteAll(CancellationToken.None);
    }

    [Test, Order(0)]
    public void CreateBucketsTest()
    {
        var storage = _host.Services.GetRequiredService<IStorage>();
        foreach (var bucketName in _bucketNames)
            storage.GetOrCreateBucket(bucketName, _defaultVolume);
    }

    [Test, Order(1)]
    public async Task GenericTest()
    {
        var storage = _host.Services.GetRequiredService<IStorage>();
        var locationList = new List<(DataLocation Location, string Hash)>();

        for (var i = 0; i < 500; i++)
        {
            var bucketName = _bucketNames[Random.Shared.Next(_bucketNames.Length)];
            var size = Random.Shared.Next(500_000, 5_000_000);
            var wData = new byte[size];
            Random.Shared.NextBytes(wData);
            var wHash = Convert.ToBase64String(SHA256.HashData(wData));
            var fileHeader = new FileHeader("test_file.tmp", "", size, DateTimeOffset.UtcNow);
            using var ms = new MemoryStream(wData);
            var location = await storage.Write(bucketName, fileHeader, ms, CancellationToken.None);
            locationList.Add((location, wHash));
        }

        foreach (var (location, wHash) in locationList)
        {
            using var ms = new MemoryStream();
            await storage.Read(location, _ => { }, ms, CancellationToken.None);
            var rData = ms.ToArray();
            var rHash = Convert.ToBase64String(SHA256.HashData(rData));
            Assert.That(rHash, Is.EqualTo(wHash));
        }
    }

    [Test, Order(2)]
    public async Task PolicyTest()
    {
        var ttlByBucket = _bucketNames.ToDictionary(x => x, _ => TimeSpan.Zero);
        var storage = _host.Services.GetRequiredService<IStorage>();
        await storage.ApplyRetentionPolicy(ttlByBucket, CancellationToken.None);
    }

    public void Dispose() =>
        _host.Dispose();
}
