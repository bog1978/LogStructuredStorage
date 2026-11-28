namespace Storage.Api.Lss.Model;

/// <summary>
/// Заголовок раздела. Раздел либо открыт для записи (<see cref="IsWarm"/> = false),
/// либо запечатан и доступен только для чтения.
/// </summary>
/// <param name="CreatedAt">Дата и время создания раздела.</param>
internal record PartHeader(
    uint Magic,
    byte Version,
    int PartNumber,
    bool IsWarm,
    DateTimeOffset CreatedAt,
    int WritePosition,
    int CommittedFileCount);
