using JetBrains.Annotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Storage.Api.DataAccess;
using Storage.Api.Dto;
using Storage.Api.Exceptions;
using Storage.Api.Internal;
using Storage.Api.Lss;
using Storage.Api.Options;
using Storage.Api.Validation;

namespace Storage.Api.Handlers.Metadata;

[UsedImplicitly]
internal sealed class CreateBucketHandler : IEndpointHandler
{
    public static IEndpointConventionBuilder[] ConfigureEndpoint(IEndpointRouteBuilder builder) =>
    [
        builder
            .MapPost("/bucket", CreateBucketAsync)
            .WithName("CreateBucket")
            .WithTags("Metadata")
    ];

    /// <summary>Создание новой корзины.</summary>
    private static async Task<Created<BucketDto>> CreateBucketAsync(
        [FromBody] BucketCreateDto createDto,
        [FromServices] ILogger<CreateBucketHandler> logger,
        [FromServices] IClusterDataAccess clusterDataAccess,
        [FromServices] IStorage storage,
        [FromServices] IOptions<StorageOptions> options,
        CancellationToken token)
    {
        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(createDto.BucketId);
        
        string? volumeKey = null;
        if (!string.IsNullOrWhiteSpace(createDto.VolumeKey))
        {
            volumeKey = createDto.VolumeKey.Trim();
            var volumes = options.Value.GetEffectiveVolumes();
            if (!volumes.ContainsKey(volumeKey))
                throw new InvalidVolumeKeyException(volumeKey);
        }

        var newBucket = await clusterDataAccess.CreateBucketAsync(normalizedBucketName, createDto.Ttl, volumeKey, token);
        storage.GetOrCreateBucket(normalizedBucketName, volumeKey);
        
        var resolvedKey = string.IsNullOrWhiteSpace(volumeKey) ? options.Value.DefaultVolume : volumeKey;
        logger.LogInformation("Создана корзина {Bucket} на томе {VolumeKey}", normalizedBucketName, resolvedKey);
        return TypedResults.Created($"/bucket/{newBucket.BucketName}", newBucket.ToDto());
    }
}
