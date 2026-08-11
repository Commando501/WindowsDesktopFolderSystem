using DesktopFolders.Core.Domain;
using DesktopFolders.Core.Persistence;

namespace DesktopFolders.Core.Tests;

internal static class Program
{
    private static async Task<int> Main()
    {
        var tests = new (string Name, Func<Task> Run)[]
        {
            ("valid library passes validation", ValidLibraryPassesValidation),
            ("missing references are reported", MissingReferencesAreReported),
            ("duplicate IDs are reported", DuplicateIdsAreReported),
            ("folder cycles are reported", FolderCyclesAreReported),
            ("JSON persistence round-trips", PersistenceRoundTrips),
            ("corrupt primary recovers from backup", CorruptPrimaryRecoversFromBackup),
            ("unsupported schema falls back to backup", UnsupportedSchemaFallsBackToBackup),
            ("save rejects an invalid library", SaveRejectsInvalidLibrary)
        };

        var failures = new List<string>();
        foreach (var test in tests)
        {
            try
            {
                await test.Run();
                Console.WriteLine($"PASS {test.Name}");
            }
            catch (Exception exception)
            {
                failures.Add(test.Name);
                Console.Error.WriteLine($"FAIL {test.Name}: {exception}");
            }
        }

        Console.WriteLine($"{tests.Length - failures.Count}/{tests.Length} tests passed.");
        return failures.Count == 0 ? 0 : 1;
    }

    private static Task ValidLibraryPassesValidation()
    {
        var library = CreateLibrary("Editor");
        var validation = LibraryValidator.Validate(library);
        Assert(validation.IsValid, FormatIssues(validation));
        return Task.CompletedTask;
    }

    private static Task MissingReferencesAreReported()
    {
        var library = CreateLibrary("Editor");
        var root = library.Folders.Single(folder => folder.Id == library.RootFolderId);
        root.Layout.Items.Add(new()
        {
            Kind = LibraryItemKind.Folder,
            TargetId = Guid.NewGuid(),
            Order = 1
        });

        var validation = LibraryValidator.Validate(library);
        Assert(
            validation.Issues.Any(issue => issue.Code == LibraryValidationCode.MissingReference),
            "Expected a missing-reference validation issue.");
        return Task.CompletedTask;
    }

    private static Task DuplicateIdsAreReported()
    {
        var library = CreateLibrary("Editor");
        var duplicateId = library.Shortcuts[0].Id;
        library.Folders.Add(new() { Id = duplicateId, Name = "Duplicate" });

        var validation = LibraryValidator.Validate(library);
        Assert(
            validation.Issues.Any(issue => issue.Code == LibraryValidationCode.DuplicateId),
            "Expected a duplicate-ID validation issue.");
        return Task.CompletedTask;
    }

    private static Task FolderCyclesAreReported()
    {
        var library = CreateLibrary("Editor");
        var root = library.Folders.Single(folder => folder.Id == library.RootFolderId);
        var child = library.Folders.Single(folder => folder.Id != library.RootFolderId);
        child.Layout.Items.Add(new()
        {
            Kind = LibraryItemKind.Folder,
            TargetId = root.Id,
            Order = 0
        });

        var validation = LibraryValidator.Validate(library);
        Assert(
            validation.Issues.Any(issue => issue.Code == LibraryValidationCode.FolderCycle),
            "Expected a folder-cycle validation issue.");
        return Task.CompletedTask;
    }

    private static async Task PersistenceRoundTrips()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var library = CreateLibrary("Editor");
            var store = new JsonLibraryStore();

            await store.SaveAsync(path, library);
            var loaded = await store.LoadAsync(path);

            Assert(loaded.Source == LibraryLoadSource.Primary, "Expected the primary document to load.");
            Assert(loaded.Library.SchemaVersion == LibrarySchema.CurrentVersion, "Schema version changed.");
            Assert(loaded.Library.Folders.Count == 2, "Folder count changed.");
            Assert(loaded.Library.Shortcuts.Single().Name == "Editor", "Shortcut name changed.");
            Assert(loaded.Library.Folders[1].Layout.Mode == FolderLayoutMode.Freeform, "Layout mode changed.");
            Assert(loaded.Library.Folders[1].Layout.Items.Single().X == 24, "Free-form X coordinate changed.");
            Assert(File.Exists(JsonLibraryStore.GetBackupPath(path)), "The initial backup was not created.");
        });
    }

    private static async Task CorruptPrimaryRecoversFromBackup()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var store = new JsonLibraryStore();
            await store.SaveAsync(path, CreateLibrary("Version one"));
            await store.SaveAsync(path, CreateLibrary("Version two"));

            await File.WriteAllTextAsync(path, "{ definitely not json");
            var loaded = await store.LoadAsync(path);

            Assert(loaded.Source == LibraryLoadSource.RecoveredBackup, "Expected backup recovery.");
            Assert(loaded.Library.Shortcuts.Single().Name == "Version one", "Recovery did not use last-known-good state.");

            var subsequentLoad = await store.LoadAsync(path);
            Assert(subsequentLoad.Source == LibraryLoadSource.Primary, "Recovery did not restore the primary file.");
            Assert(subsequentLoad.Library.Shortcuts.Single().Name == "Version one", "Restored primary changed data.");
        });
    }

    private static async Task UnsupportedSchemaFallsBackToBackup()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var store = new JsonLibraryStore();
            await store.SaveAsync(path, CreateLibrary("Supported"));
            var json = await File.ReadAllTextAsync(path);
            await File.WriteAllTextAsync(path, json.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 999"));

            var loaded = await store.LoadAsync(path);

            Assert(loaded.Source == LibraryLoadSource.RecoveredBackup, "Expected unsupported schema recovery.");
            Assert(loaded.Library.Shortcuts.Single().Name == "Supported", "Backup data changed.");
        });
    }

    private static async Task SaveRejectsInvalidLibrary()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var library = CreateLibrary("Editor") with { RootFolderId = Guid.NewGuid() };
            var store = new JsonLibraryStore();

            await AssertThrowsAsync<InvalidLibraryException>(() => store.SaveAsync(path, library));
            Assert(!File.Exists(path), "An invalid library was written.");
        });
    }

    private static DesktopLibrary CreateLibrary(string shortcutName)
    {
        var rootId = Guid.NewGuid();
        var folderId = Guid.NewGuid();
        var shortcutId = Guid.NewGuid();

        return new()
        {
            RootFolderId = rootId,
            Folders =
            [
                new()
                {
                    Id = rootId,
                    Name = "Desktop",
                    Layout = new()
                    {
                        Mode = FolderLayoutMode.Grid,
                        Columns = 5,
                        Items =
                        [
                            new()
                            {
                                Kind = LibraryItemKind.Folder,
                                TargetId = folderId,
                                Order = 0
                            }
                        ]
                    }
                },
                new()
                {
                    Id = folderId,
                    Name = "Development",
                    Layout = new()
                    {
                        Mode = FolderLayoutMode.Freeform,
                        Items =
                        [
                            new()
                            {
                                Kind = LibraryItemKind.Shortcut,
                                TargetId = shortcutId,
                                Order = 0,
                                X = 24,
                                Y = 48
                            }
                        ]
                    },
                    Style = new()
                    {
                        ClosedIconAssetPath = "assets/development.png",
                        LabelColor = "#FFB7E4FF",
                        BackgroundColor = "#D91D2733",
                        BackgroundImageAssetPath = "assets/development-background.png",
                        BackgroundOpacity = 0.85
                    }
                }
            ],
            Shortcuts =
            [
                new()
                {
                    Id = shortcutId,
                    Name = shortcutName,
                    TargetKind = ShortcutTargetKind.Application,
                    Target = @"C:\Tools\Editor.exe",
                    Arguments = "--new-window"
                }
            ]
        };
    }

    private static async Task InTemporaryDirectory(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DesktopFolders.Core.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await action(directory);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task AssertThrowsAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private static string FormatIssues(LibraryValidationResult result) =>
        string.Join(Environment.NewLine, result.Issues.Select(issue => issue.Message));

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
