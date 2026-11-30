using JetBrains.Annotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Storage.Api.Internal;
using Storage.Api.Options;

namespace Storage.Api.Handlers.Metadata;

[UsedImplicitly]
internal sealed class GetVolumesHandler : IEndpointHandler
{
    public static IEndpointConventionBuilder[] ConfigureEndpoint(IEndpointRouteBuilder builder) =>
    [
        builder
            .MapGet("/volume", GetVolumesAsync)
            .WithName("GetVolumes")
            .WithTags("Metadata")
    ];

    /// <summary>Список ключей корневых томов хранения.</summary>
    private static Ok<List<string>> GetVolumesAsync(
        [FromServices] IOptions<StorageOptions> options)
    {
        var volumeKeys = options.Value.GetEffectiveVolumes().Keys.ToList();
        return TypedResults.Ok(volumeKeys);
    }
}