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

    public static Task PersistsAfterDebounceWithoutExplicitFlush() =>
        TestSupport.InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var store = new JsonLibraryStore(Path.Combine(directory, "assets"));
            await using var coordinator = new LibrarySaveCoordinator(store, path, TimeSpan.FromMilliseconds(20));
            var initial = DefaultLibraryFactory.Create();
            var requested = initial with
            {
                Folders = [.. initial.Folders.Select(folder => folder.Id == initial.RootFolderId
                    ? folder with { Name = "Debounced root" }
                    : folder)]
            };

            coordinator.RequestSave(requested);
            await Task.Delay(TimeSpan.FromMilliseconds(100));

            TestSupport.Assert(File.Exists(path), "The debounced save did not create persisted storage.");
            var loaded = await store.LoadAsync(path);
            TestSupport.Assert(
                loaded.Library.Folders.Single(folder => folder.Id == loaded.Library.RootFolderId).Name == "Debounced root",
                "The debounced save did not persist the requested snapshot.");
        });
}
