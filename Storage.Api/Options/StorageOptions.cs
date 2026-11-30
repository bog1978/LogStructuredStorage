using System.ComponentModel.DataAnnotations;

namespace Storage.Api.Options;

internal class StorageOptions : IOptionsBase, IValidatableObject
{
    public static string SectionName => nameof(StorageOptions);

    /// <summary>Ключ тома по умолчанию для создания новых корзин.</summary>
    [Required(AllowEmptyStrings = false)]
    public string DefaultVolume { get; set; } = string.Empty;

    /// <summary>Корневые пути хранения: ключ тома → абсолютный путь.</summary>
    public Dictionary<string, string> Volumes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [Required, Range(100, 1024)]
    public int PartSizeMb { get; set; } = 100;

    [Required(AllowEmptyStrings = false)]
    public string ConnectionString { get; set; } = string.Empty;

    [Required]
    public TimeSpan PolicyInterval { get; set; } = TimeSpan.FromSeconds(60);

    [Range(1, 16)]
    public int BodySizeLimitMb { get; set; }

    /// <summary>Возвращает словарь томов из конфигурации.</summary>
    public Dictionary<string, string> GetEffectiveVolumes() => Volumes;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Volumes.ContainsKey(DefaultVolume))
            yield return new ValidationResult(
                $"DefaultVolume '{DefaultVolume}' не найден среди настроенных Volumes.",
                [nameof(DefaultVolume)]);
    }
}
