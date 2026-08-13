using DesktopFolders.App.Services;
using DesktopFolders.Core.Persistence;
using System.IO;

namespace DesktopFolders.App.Tests;

internal static class SaveCoordinatorTests
{
    public static Task PersistsLatestSnapshot() =>
        TestSupport.InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var store = new JsonLibraryStore(Path.Combine(directory, "assets"));
            await using var coordinator = new LibrarySaveCoordinator(store, path, TimeSpan.FromMilliseconds(20));
            var first = DefaultLibraryFactory.Create();
            var second = first with
            {
                Folders = [.. first.Folders.Select(folder => folder.Id == first.RootFolderId
                    ? folder with { Name = "Latest root" }
                    : folder)]
            };

            coordinator.RequestSave(first);
            coordinator.RequestSave(second);
            await coordinator.FlushAsync();

            var loaded = await store.LoadAsync(path);
            TestSupport.Assert(
                loaded.Library.Folders.Single(folder => folder.Id == loaded.Library.RootFolderId).Name == "Latest root",
                "Flush did not persist the latest requested snapshot.");
        });
}
