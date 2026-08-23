using DesktopFolders.Core.Domain;
using DesktopFolders.Core.Persistence;
using System.IO;

namespace DesktopFolders.App.Services;

public sealed record LibraryBootstrapResult(
    DesktopLibrary Library,
    LibraryLoadSource Source,
    bool CreatedDefault);

public sealed class LibraryBootstrapper(JsonLibraryStore store)
{
    public async Task<LibraryBootstrapResult> LoadOrCreateAsync(
        string libraryPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);

        var backupPath = JsonLibraryStore.GetBackupPath(libraryPath);
        if (!File.Exists(libraryPath) && !File.Exists(backupPath))
        {
            var library = DefaultLibraryFactory.Create();
            await store.SaveAsync(libraryPath, library, cancellationToken).ConfigureAwait(false);
            return new(library, LibraryLoadSource.Primary, CreatedDefault: true);
        }

        var loaded = await store.LoadAsync(libraryPath, cancellationToken).ConfigureAwait(false);
        return new(loaded.Library, loaded.Source, CreatedDefault: false);
    }
}
