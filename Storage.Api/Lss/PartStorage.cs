using System.Text;
using DotNext.Threading;
using Storage.Api.Exceptions;
using Storage.Api.Internal;
using Storage.Api.Lss.Model;

namespace Storage.Api.Lss;

internal sealed class PartStorage : IDisposable
{
    private readonly AsyncReaderWriterLock _lock = new();
    private readonly List<PartIndexEntry> _indexEntries;
    private BinaryWriter? _writer;
    private PartHeader _partHeader;
    private readonly string _partPath;
    private bool _disposed;

    private PartStorage(string partPath, PartHeader partHeader, List<PartIndexEntry> indexEntries, BinaryWriter? writer)
    {
        _partPath = partPath;
        _partHeader = partHeader;
        _indexEntries = indexEntries;
        _writer = writer;
        PartNumber = _partHeader.PartNumber;

        // Времена берутся из индекса: заголовок хранит только время создания раздела.
        foreach (var entry in indexEntries)
            AccountTime(entry.CreatedAt);
    }

    /// <summary>Раздел запечатан и доступен только для чтения.</summary>
    public bool IsWarm => _partHeader.IsWarm;

    /// <summary>Время добавления первого файла в раздел. <c>null</c>, если записей нет.</summary>
    public DateTimeOffset? MinTime { get; private set; }

    /// <summary>Время добавления последнего файла в раздел. <c>null</c>, если записей нет.</summary>
    public DateTimeOffset? MaxTime { get; private set; }

    public int PartNumber { get; }

    internal string PartPath => _partPath;

    public async Task<int> TryWrite(FileHeader fileHeader, Stream inStream, CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Запись файла {fileHeader.FileName} в раздел {_partPath}");
        var isLocked = false;
        try
        {
            await _lock.EnterWriteLockAsync(token);
            isLocked = true;

            if (_partHeader.IsWarm)
            {
                activity?.AddEvent($"Раздел {_partPath} запечатан — запись невозможна");
                return -1;
            }

            if (_writer == null)
                throw new InvalidOperationException("Writer равен null");
            if (fileHeader.Length < 0)
                throw new InvalidDataException("Размер файла не может быть отрицательным.");
            if (inStream.CanSeek && inStream.Length - inStream.Position != fileHeader.Length)
                throw new InvalidOperationException("Несоответствие длины файла");

            var dataEntry = new PartDataEntry(fileHeader.FileName, fileHeader.ContentType);
            using var metadataHeader = new MemoryStream();
            using (var metadataWriter = new BinaryWriter(metadataHeader, Encoding.UTF8, leaveOpen: true))
                metadataWriter.WriteDataEntry(dataEntry);
            metadataHeader.Position = 0;
            var recordLength = checked(metadataHeader.Length + fileHeader.Length);
            var recordOffset = _partHeader.WritePosition;
            var stream = _writer.BaseStream;

            if (_indexEntries.Count >= HeaderExt.MaxIndexEntries ||
                recordOffset < HeaderExt.HeaderZoneSize ||
                recordLength > stream.Length - recordOffset)
            {
                _partHeader = _writer.MakeWarmPart(_partHeader);
                Close();
                activity?.AddEvent($"Запись файла {fileHeader.FileName} в раздел {_partPath} не удалась: закончилась зона данных или индекс. Раздел запечатан.");
                return -1;
            }

            var fileIndex = _indexEntries.Count;
            var recordEnd = checked(recordOffset + recordLength);
            try
            {
                stream.Position = recordOffset;
                await metadataHeader.CopyToAsync(stream, token);
                await inStream.CopyExactlyAsync(stream, fileHeader.Length, token);
                _writer.Flush();

                var indexEntry = new PartIndexEntry(recordOffset, fileHeader.Length, fileHeader.CreatedAt);
                stream.Position = HeaderExt.HeaderSize + (long)fileIndex * HeaderExt.IndexEntrySize;
                _writer.WriteIndexEntry(indexEntry);
                _writer.Flush();

                _partHeader = _writer.UpdateWritePosition(_partHeader, checked((int)recordEnd));
                _indexEntries.Add(indexEntry);
                AccountTime(fileHeader.CreatedAt);
                stream.Position = recordEnd;

                activity?.AddEvent($"Файл {fileHeader.FileName} записан в раздел {_partPath}. Индекс: {fileIndex}");
                return fileIndex;
            }
            catch
            {
                if (_writer != null && !_partHeader.IsWarm)
                    stream.Position = _partHeader.WritePosition;
                throw;
            }
        }
        catch (Exception ex)
        {
            activity?.SetError(ex);
            throw;
        }
        finally
        {
            if (isLocked)
                _lock.Release();
        }
    }

    public async Task Read(
        int fileIndex,
        string bucketName,
        Stream outStream,
        Action<FileHeader> headersCallback,
        CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Чтение файла с индексом {fileIndex} из раздела {_partPath}");
        var isLocked = false;
        try
        {
            await _lock.EnterReadLockAsync(token);
            isLocked = true;

            if (fileIndex < 0 || fileIndex >= _indexEntries.Count)
                throw new BucketFileNotFoundException(bucketName, $"индекс {fileIndex} в разделе {PartNumber}");

            var entry = _indexEntries[fileIndex];
            await using var stream = new FileStream(_partPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (entry.RecordOffset < HeaderExt.HeaderZoneSize ||
                entry.RecordOffset >= stream.Length ||
                entry.FileLength < 0)
            {
                throw new InvalidDataException($"Некорректная индексная запись {fileIndex} в разделе {_partPath}.");
            }

            stream.Position = entry.RecordOffset;
            using var reader = new BinaryReader(stream);
            var dataEntry = reader.ReadDataEntry();
            var fileHeader = new FileHeader(dataEntry.FileName, dataEntry.ContentType, entry.FileLength, entry.CreatedAt);
            headersCallback(fileHeader);
            await stream.CopyExactlyAsync(outStream, entry.FileLength, token);
            activity?.AddEvent($"Файл {fileHeader.FileName} прочитан из раздела {_partPath}. Размер: {fileHeader.Length} байт");
        }
        catch (Exception ex)
        {
            activity?.SetError(ex);
            throw;
        }
        finally
        {
            if (isLocked)
                _lock.Release();
        }
    }

    /// <summary>Удаляет файл раздела с диска.</summary>
    public async Task Delete(CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Удаление раздела {_partPath}");

        var isLocked = false;
        try
        {
            await _lock.EnterWriteLockAsync(token);
            isLocked = true;
            Close();
            File.Delete(_partPath);
            activity?.AddEvent($"Раздел {_partPath} удален");
        }
        catch (Exception ex)
        {
            activity?.SetError(ex);
            throw;
        }
        finally
        {
            if (isLocked)
                _lock.Release();
        }
    }

    /// <summary>
    /// Удаляет запечатанный раздел, если истёк срок хранения.
    /// Открытый для записи раздел политикой не трогается.
    /// </summary>
    /// <returns><c>true</c>, если раздел был удалён.</returns>
    public async Task<bool> ApplyRetentionPolicy(TimeSpan ttl, CancellationToken token)
    {
        using var activity = StorageTelemetry.Activity.StartActivity()
            ?.WithDisplayName($"Применение политики хранения для раздела {_partPath}");

        var isLocked = false;
        try
        {
            await _lock.EnterWriteLockAsync(token);
            isLocked = true;

            if (!_partHeader.IsWarm)
            {
                activity?.AddEvent($"Раздел {_partPath} открыт для записи — политика не применяется");
                return false;
            }

            // Пустой запечатанный раздел стареет от времени создания.
            var maxTime = MaxTime ?? _partHeader.CreatedAt;
            if (maxTime + ttl >= DateTimeOffset.UtcNow)
                return false;

            activity?.AddEvent($"Раздел {_partPath} удален (MaxTime={maxTime}, Ttl={ttl})");
            Close();
            File.Delete(_partPath);
            return true;
        }
        catch (Exception ex)
        {
            activity?.SetError(ex);
            throw;
        }
        finally
        {
            if (isLocked)
                _lock.Release();
        }
    }

    private void Close()
    {
        if (_writer == null)
            return;
        _writer.Flush();
        _writer.Dispose();
        _writer = null;
    }

    /// <summary>Учитывает время создания файла в диапазоне времени раздела.</summary>
    private void AccountTime(DateTimeOffset fileCreatedAt)
    {
        if (MinTime == null || fileCreatedAt < MinTime)
            MinTime = fileCreatedAt;
        if (MaxTime == null || fileCreatedAt > MaxTime)
            MaxTime = fileCreatedAt;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Close();
        _lock.Dispose();
    }

    public static PartStorage Create(string partPath)
    {
        var (partHeader, indexEntries, writer) = PartFileLoader.Load(partPath);
        return new PartStorage(partPath, partHeader, indexEntries, writer);
    }

    public static PartStorage Create(string rootPath, int partNumber, int partSizeMb)
    {
        if (!Directory.Exists(rootPath))
            Directory.CreateDirectory(rootPath);
        var partPath = Path.Combine(rootPath, $"{partNumber:0000000000}.lss");
        var stream = new FileStream(partPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.ReadWrite);
        stream.SetLength(partSizeMb * 1024L * 1024L);
        var writer = new BinaryWriter(stream);
        var partHeader = writer.CreatePartHeader(new PartHeader(
            HeaderExt.FormatMagic,
            HeaderExt.FormatVersion,
            partNumber,
            IsWarm: false,
            CreatedAt: DateTimeOffset.UtcNow,
            WritePosition: HeaderExt.HeaderZoneSize,
            CommittedFileCount: 0));
        stream.Position = HeaderExt.HeaderZoneSize;
        return new PartStorage(partPath, partHeader, [], writer);
    }
}
