using DesktopFolders.App.Services;
using DesktopFolders.Core.Persistence;
using System.IO;

namespace DesktopFolders.App.Tests;

internal static class BootstrapTests
{
    public static Task CreatesDefaultsOnlyWhenAbsent() =>
        TestSupport.InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var store = new JsonLibraryStore(Path.Combine(directory, "assets"));
            var bootstrapper = new LibraryBootstrapper(store);

            var first = await bootstrapper.LoadOrCreateAsync(path);
            TestSupport.Assert(first.CreatedDefault && File.Exists(path), "Expected a persisted first-run library.");

            var replacement = first.Library with
            {
                Folders = [.. first.Library.Folders.Select(folder => folder.Id == first.Library.RootFolderId
                    ? folder with { Name = "Persisted root" }
                    : folder)]
            };
            await store.SaveAsync(path, replacement);

            var second = await bootstrapper.LoadOrCreateAsync(path);
            TestSupport.Assert(!second.CreatedDefault, "An existing library was replaced with defaults.");
            TestSupport.Assert(
                second.Library.Folders.Single(folder => folder.Id == second.Library.RootFolderId).Name == "Persisted root",
                "The persisted library was not loaded.");
        });

    public static Task PreservesCorruptDocuments() =>
        TestSupport.InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var backupPath = JsonLibraryStore.GetBackupPath(path);
            await File.WriteAllTextAsync(path, "{ corrupt primary");
            await File.WriteAllTextAsync(backupPath, "{ corrupt backup");

            await TestSupport.AssertThrowsAsync<LibraryLoadException>(
                () => new LibraryBootstrapper(new JsonLibraryStore(Path.Combine(directory, "assets"))).LoadOrCreateAsync(path));

            TestSupport.Assert(await File.ReadAllTextAsync(path) == "{ corrupt primary", "The corrupt primary was overwritten.");
            TestSupport.Assert(await File.ReadAllTextAsync(backupPath) == "{ corrupt backup", "The corrupt backup was overwritten.");
        });
}
