using JetBrains.Annotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Storage.Api.Dto;
using Storage.Api.Internal;
using Storage.Api.Lss;
using Storage.Api.Lss.Model;
using Storage.Api.Validation;

namespace Storage.Api.Handlers.File;

[UsedImplicitly]
internal class UploadFileHandler : IEndpointHandler
{
    public static IEndpointConventionBuilder[] ConfigureEndpoint(IEndpointRouteBuilder builder) =>
    [
        builder
            .MapPost("/file/{bucketId}", UploadFileAsync)
            .DisableAntiforgery()
            .WithName("UploadFile")
            .WithTags("File")
    ];

    /// <summary>Загрузка файла в хранилище.</summary>
    private static async Task<Created<string>> UploadFileAsync(
        [FromRoute] string bucketId,
        [FromForm] IFormFile formFile,
        [FromServices] ILogger<UploadFileHandler> logger,
        [FromServices] IStorage storage,
        CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Загрузка файла {formFile.FileName} в корзину {bucketId}");

        var normalizedBucketName = BucketNameValidator.NormalizeAndValidate(bucketId);

        // Корзина уже в памяти после старта (см. Storage.LoadBuckets / CreateBucketHandler) — в БД не идём.
        var bucketStorage = storage.GetBucket(normalizedBucketName);

        var fileHeader = new FileHeader(
            formFile.FileName,
            formFile.ContentType,
            (int)formFile.Length,
            DateTimeOffset.UtcNow);

        await using var data = formFile.OpenReadStream();
        var location = await bucketStorage.Write(fileHeader, data, token);

        var fileKey = MappingExt.GetFileKey(normalizedBucketName, location.PartNumber, location.FileIndex);

        activity?.AddEvent($"Файл {formFile.FileName} успешно загружен. Ключ: {fileKey}");

        return TypedResults.Created($"/file/{fileKey}", fileKey);
    }
}