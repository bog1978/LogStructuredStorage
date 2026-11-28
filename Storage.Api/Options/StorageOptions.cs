using System.ComponentModel.DataAnnotations;

namespace Storage.Api.Options;

internal class StorageOptions : IOptionsBase
{
    public static string SectionName => nameof(StorageOptions);

    /// <summary>Каталог, в котором хранятся разделы (.lss) всех корзин.</summary>
    [Required(AllowEmptyStrings = false)]
    public string DataPath { get; set; } = string.Empty;

    [Required, Range(100, 1024)]
    public int PartSizeMb { get; set; } = 100;

    [Required(AllowEmptyStrings = false)]
    public string ConnectionString { get; set; } = string.Empty;

    [Required]
    public TimeSpan PolicyInterval { get; set; } = TimeSpan.FromSeconds(60);

    [Range(1, 16)]
    public int BodySizeLimitMb { get; set; }
}
