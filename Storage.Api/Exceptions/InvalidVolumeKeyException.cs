namespace Storage.Api.Exceptions;

internal sealed class InvalidVolumeKeyException(string? volumeKey)
    : BadRequestException($"Том '{volumeKey}' не найден среди настроенных корневых путей хранения.");