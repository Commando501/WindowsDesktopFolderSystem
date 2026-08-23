using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.Core.Persistence;

public enum LibraryLoadSource
{
    Primary,
    RecoveredBackup
}

public sealed record LibraryLoadResult(DesktopLibrary Library, LibraryLoadSource Source);

/// <summary>
/// Persists a library as versioned JSON. Writes occur to the destination directory
/// and are atomically swapped into place. The backup always represents a library
/// that was validated before it became last-known-good state.
/// </summary>
public sealed class JsonLibraryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();
    private readonly string _managedAssetRoot;

    public JsonLibraryStore(string managedAssetRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(managedAssetRoot);
        _managedAssetRoot = Path.GetFullPath(managedAssetRoot);
    }

    public static string GetBackupPath(string primaryPath) => primaryPath + ".bak";

    public async Task SaveAsync(
        string primaryPath,
        DesktopLibrary library,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryPath);
        ArgumentNullException.ThrowIfNull(library);

        EnsureValid(library);

        var fullPrimaryPath = Path.GetFullPath(primaryPath);
        var directory = Path.GetDirectoryName(fullPrimaryPath)
            ?? throw new ArgumentException("The library path must have a parent directory.", nameof(primaryPath));
        var backupPath = GetBackupPath(fullPrimaryPath);
        var temporaryPath = CreateTemporaryPath(fullPrimaryPath, "save");

        Directory.CreateDirectory(directory);

        try
        {
            await WriteDocumentAsync(temporaryPath, library, cancellationToken).ConfigureAwait(false);

            if (File.Exists(fullPrimaryPath))
            {
                var primaryIsValid = await IsValidLibraryFileAsync(fullPrimaryPath, cancellationToken)
                    .ConfigureAwait(false);
                File.Replace(
                    temporaryPath,
                    fullPrimaryPath,
                    primaryIsValid ? backupPath : null,
                    ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temporaryPath, fullPrimaryPath);
            }

            if (!File.Exists(backupPath))
            {
                await CreateInitialBackupAsync(fullPrimaryPath, backupPath, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            TryDelete(temporaryPath);
        }
    }

    public async Task<LibraryLoadResult> LoadAsync(
        string primaryPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryPath);

        var fullPrimaryPath = Path.GetFullPath(primaryPath);
        var backupPath = GetBackupPath(fullPrimaryPath);

        try
        {
            var primary = await ReadDocumentAsync(fullPrimaryPath, cancellationToken).ConfigureAwait(false);
            return new(primary, LibraryLoadSource.Primary);
        }
        catch (Exception primaryFailure) when (IsRecoverableReadFailure(primaryFailure))
        {
            try
            {
                var backup = await ReadDocumentAsync(backupPath, cancellationToken).ConfigureAwait(false);
                RestorePrimaryFromBackup(fullPrimaryPath, backupPath);
                return new(backup, LibraryLoadSource.RecoveredBackup);
            }
            catch (Exception backupFailure) when (IsRecoverableReadFailure(backupFailure))
            {
                throw new LibraryLoadException(fullPrimaryPath, primaryFailure, backupFailure);
            }
        }
    }

    private async Task WriteDocumentAsync(
        string path,
        DesktopLibrary library,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 16 * 1024,
            FileOptions.Asynchronous | FileOptions.WriteThrough);
        await using var limitedStream = new ByteLimitedWriteStream(stream, LibraryLimits.MaxJsonBytes);
        await JsonSerializer.SerializeAsync(limitedStream, library, SerializerOptions, cancellationToken)
            .ConfigureAwait(false);
        await limitedStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private async Task<DesktopLibrary> ReadDocumentAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 16 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length > LibraryLimits.MaxJsonBytes)
        {
            throw new LibraryDocumentTooLargeException();
        }

        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (!json.RootElement.TryGetProperty("schemaVersion", out var versionElement)
            || !versionElement.TryGetInt32(out var schemaVersion))
        {
            throw new InvalidDataException("The library does not contain a numeric schemaVersion.");
        }

        if (schemaVersion != LibrarySchema.CurrentVersion)
        {
            throw new UnsupportedLibrarySchemaException(schemaVersion);
        }

        var library = json.RootElement.Deserialize<DesktopLibrary>(SerializerOptions)
            ?? throw new InvalidDataException("The library JSON contains no document.");
        EnsureValid(library);
        return library;
    }

    private async Task<bool> IsValidLibraryFileAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            await ReadDocumentAsync(path, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (IsRecoverableReadFailure(exception))
        {
            return false;
        }
    }

    private static async Task CreateInitialBackupAsync(
        string primaryPath,
        string backupPath,
        CancellationToken cancellationToken)
    {
        var temporaryBackupPath = CreateTemporaryPath(backupPath, "backup");
        try
        {
            await using (var source = new FileStream(
                primaryPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            await using (var destination = new FileStream(
                temporaryBackupPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 16 * 1024,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
                destination.Flush(flushToDisk: true);
            }

            File.Move(temporaryBackupPath, backupPath);
        }
        finally
        {
            TryDelete(temporaryBackupPath);
        }
    }

    private static void RestorePrimaryFromBackup(string primaryPath, string backupPath)
    {
        var recoveryPath = CreateTemporaryPath(primaryPath, "recovery");
        try
        {
            File.Copy(backupPath, recoveryPath);
            if (File.Exists(primaryPath))
            {
                File.Replace(recoveryPath, primaryPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(recoveryPath, primaryPath);
            }
        }
        finally
        {
            TryDelete(recoveryPath);
        }
    }

    private void EnsureValid(DesktopLibrary library)
    {
        var validation = LibraryValidator.Validate(library, _managedAssetRoot);
        if (!validation.IsValid)
        {
            throw new InvalidLibraryException(validation.Issues);
        }
    }

    private static bool IsRecoverableReadFailure(Exception exception) => exception is
        IOException
        or UnauthorizedAccessException
        or JsonException
        or InvalidLibraryException
        or UnsupportedLibrarySchemaException;

    private static string CreateTemporaryPath(string destinationPath, string purpose) =>
        $"{destinationPath}.{purpose}.{Guid.NewGuid():N}.tmp";

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // The committed document is already safe. A stale uniquely named temp
            // file can be cleaned up on a later maintenance pass.
        }
        catch (UnauthorizedAccessException)
        {
            // See above; never mask the result of the primary persistence action.
        }
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }

    private sealed class ByteLimitedWriteStream(Stream inner, long byteLimit) : Stream
    {
        private long _bytesWritten;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _bytesWritten;
        public override long Position
        {
            get => _bytesWritten;
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            inner.FlushAsync(cancellationToken);

        public override void Write(byte[] buffer, int offset, int count)
        {
            EnsureCapacity(count);
            inner.Write(buffer, offset, count);
            _bytesWritten += count;
        }

        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            EnsureCapacity(buffer.Length);
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _bytesWritten += buffer.Length;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Flush();
            }
            base.Dispose(disposing);
        }

        private void EnsureCapacity(int additionalBytes)
        {
            if (additionalBytes < 0 || _bytesWritten > byteLimit - additionalBytes)
            {
                throw new LibraryDocumentTooLargeException();
            }
        }
    }
}
