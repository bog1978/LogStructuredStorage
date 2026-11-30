namespace Storage.Api.Dto;

internal sealed record BucketDto(
    string BucketId,
    TimeSpan Ttl,
    string? VolumeKey);