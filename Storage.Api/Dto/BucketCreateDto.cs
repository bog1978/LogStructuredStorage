using System.ComponentModel.DataAnnotations;

namespace Storage.Api.Dto;

internal sealed record BucketCreateDto(
    string BucketId,
    [property: Range(typeof(TimeSpan), "00:00:00", "36500.00:00:00", ErrorMessage = "Срок хранения должен быть неотрицательным и не больше 100 лет.")]
    TimeSpan Ttl,
    // Ключ тома, в котором создается корзина. Null — используется том 'default'.
    [MaxLength(32)]
    string? VolumeKey);
