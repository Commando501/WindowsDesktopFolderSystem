using DesktopFolders.Core.Domain;
using DesktopFolders.Core.Persistence;

namespace DesktopFolders.Core.Tests;

internal static class Program
{
    private const int MaxJsonBytes = 4 * 1024 * 1024;
    private const int MaxFolders = 1_024;
    private const int MaxShortcuts = 8_192;
    private const int MaxPlacementsPerFolder = 8_192;
    private const int MaxNameLength = 256;
    private const int MaxTargetLength = 2_048;
    private const int MaxArgumentsLength = 4_096;
    private const int MaxWorkingDirectoryLength = 1_024;
    private const double MaxCoordinateMagnitude = 1_000_000;

    private static async Task<int> Main(string[] args)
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
            ("save rejects an invalid library", SaveRejectsInvalidLibrary),
            ("load rejects JSON over the byte limit", LoadRejectsOversizedJson),
            ("save rejects JSON over the byte limit", SaveRejectsOversizedJson),
            ("entity counts are bounded", EntityCountsAreBounded),
            ("placement counts are bounded", PlacementCountsAreBounded),
            ("persisted strings are bounded", PersistedStringsAreBounded),
            ("coordinates are finite and bounded", CoordinatesAreFiniteAndBounded),
            ("colors use a supported hex format", ColorsUseSupportedHexFormat),
            ("shortcut targets are constrained by kind", ShortcutTargetsAreConstrainedByKind),
            ("missing shortcut targets are validation issues", MissingShortcutTargetsAreValidationIssues),
            ("shell and script targets are rejected", ShellAndScriptTargetsAreRejected),
            ("asset paths stay within the managed root", AssetPathsStayWithinManagedRoot)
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
        var validation = Validate(library);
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

        var validation = Validate(library);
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

        var validation = Validate(library);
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

        var validation = Validate(library);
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
            var store = CreateStore(directory);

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
            var store = CreateStore(directory);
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
            var store = CreateStore(directory);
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
            var store = CreateStore(directory);

            await AssertThrowsAsync<InvalidLibraryException>(() => store.SaveAsync(path, library));
            Assert(!File.Exists(path), "An invalid library was written.");
        });
    }

    private static async Task LoadRejectsOversizedJson()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var json = """{"schemaVersion":1,"rootFolderId":"00000000-0000-0000-0000-000000000000","folders":[],"shortcuts":[]}""";
            await File.WriteAllTextAsync(path, json + new string(' ', MaxJsonBytes));

            var exception = await AssertThrowsAsync<LibraryLoadException>(
                () => CreateStore(directory).LoadAsync(path));

            Assert(
                exception.PrimaryFailure is LibraryDocumentTooLargeException,
                "Expected the oversized primary document to be rejected before parsing.");
        });
    }

    private static async Task SaveRejectsOversizedJson()
    {
        await InTemporaryDirectory(async directory =>
        {
            var path = Path.Combine(directory, "library.json");
            var library = CreateLibrary("Editor");
            library.Shortcuts.Clear();
            library.Folders.Single(folder => folder.Id != library.RootFolderId).Layout.Items.Clear();
            for (var index = 0; index < 2_100; index++)
            {
                library.Shortcuts.Add(new()
                {
                    Id = Guid.NewGuid(),
                    Name = $"Shortcut {index}",
                    TargetKind = ShortcutTargetKind.Application,
                    Target = new string('x', MaxTargetLength - 4) + ".exe"
                });
            }

            await AssertThrowsAsync<LibraryDocumentTooLargeException>(
                () => CreateStore(directory).SaveAsync(path, library));
            Assert(!File.Exists(path), "An oversized library was committed.");
        });
    }

    private static Task EntityCountsAreBounded()
    {
        var tooManyFolders = CreateLibrary("Editor");
        for (var index = tooManyFolders.Folders.Count; index <= MaxFolders; index++)
        {
            tooManyFolders.Folders.Add(new() { Id = Guid.NewGuid(), Name = $"Folder {index}" });
        }

        AssertHasLimitIssue(tooManyFolders, "Expected the folder count limit to be enforced.");

        var tooManyShortcuts = CreateLibrary("Editor");
        for (var index = tooManyShortcuts.Shortcuts.Count; index <= MaxShortcuts; index++)
        {
            tooManyShortcuts.Shortcuts.Add(new()
            {
                Id = Guid.NewGuid(),
                Name = $"Shortcut {index}",
                Target = "safe.exe"
            });
        }

        AssertHasLimitIssue(tooManyShortcuts, "Expected the shortcut count limit to be enforced.");
        return Task.CompletedTask;
    }

    private static Task PlacementCountsAreBounded()
    {
        var library = CreateLibrary("Editor");
        var root = library.Folders.Single(folder => folder.Id == library.RootFolderId);
        root.Layout.Items.Clear();
        for (var index = 0; index <= MaxPlacementsPerFolder; index++)
        {
            root.Layout.Items.Add(new()
            {
                Kind = LibraryItemKind.Shortcut,
                TargetId = Guid.NewGuid(),
                Order = index
            });
        }

        AssertHasLimitIssue(library, "Expected the per-folder placement count limit to be enforced.");
        return Task.CompletedTask;
    }

    private static Task PersistedStringsAreBounded()
    {
        var cases = new (string Name, Func<DesktopLibrary, DesktopLibrary> Mutate)[]
        {
            ("folder name", library => ReplaceChildFolder(library, folder => folder with
            {
                Name = new string('n', MaxNameLength + 1)
            })),
            ("shortcut name", library => ReplaceShortcut(library, shortcut => shortcut with
            {
                Name = new string('n', MaxNameLength + 1)
            })),
            ("shortcut target", library => ReplaceShortcut(library, shortcut => shortcut with
            {
                Target = new string('t', MaxTargetLength + 1)
            })),
            ("shortcut arguments", library => ReplaceShortcut(library, shortcut => shortcut with
            {
                Arguments = new string('a', MaxArgumentsLength + 1)
            })),
            ("working directory", library => ReplaceShortcut(library, shortcut => shortcut with
            {
                WorkingDirectory = new string('w', MaxWorkingDirectoryLength + 1)
            }))
        };

        foreach (var testCase in cases)
        {
            var validation = Validate(testCase.Mutate(CreateLibrary("Editor")));
            Assert(!validation.IsValid, $"Expected an overlong {testCase.Name} to be rejected.");
        }

        return Task.CompletedTask;
    }

    private static Task CoordinatesAreFiniteAndBounded()
    {
        var invalidCoordinates = new[]
        {
            double.NaN,
            double.PositiveInfinity,
            double.NegativeInfinity,
            MaxCoordinateMagnitude + 1,
            -MaxCoordinateMagnitude - 1
        };

        foreach (var coordinate in invalidCoordinates)
        {
            var invalidX = CreateLibrary("Editor");
            ReplaceOnlyPlacement(invalidX, placement => placement with { X = coordinate });
            Assert(!Validate(invalidX).IsValid, $"Expected X coordinate '{coordinate}' to be rejected.");

            var invalidY = CreateLibrary("Editor");
            ReplaceOnlyPlacement(invalidY, placement => placement with { Y = coordinate });
            Assert(!Validate(invalidY).IsValid, $"Expected Y coordinate '{coordinate}' to be rejected.");
        }

        return Task.CompletedTask;
    }

    private static Task ColorsUseSupportedHexFormat()
    {
        var validSixDigit = ReplaceChildFolder(
            CreateLibrary("Editor"),
            folder => folder with { Style = folder.Style with { LabelColor = "#A1B2C3" } });
        Assert(Validate(validSixDigit).IsValid, "Expected a six-digit RGB color to be accepted.");

        var invalidColors = new[] { "red", "#FFF", "#GGFFFFFF", "#123456789" };
        foreach (var color in invalidColors)
        {
            var folderColor = ReplaceChildFolder(
                CreateLibrary("Editor"),
                folder => folder with { Style = folder.Style with { BackgroundColor = color } });
            Assert(!Validate(folderColor).IsValid, $"Expected invalid folder color '{color}' to be rejected.");

            var shortcutColor = ReplaceShortcut(
                CreateLibrary("Editor"),
                shortcut => shortcut with { Style = shortcut.Style with { LabelColor = color } });
            Assert(!Validate(shortcutColor).IsValid, $"Expected invalid shortcut color '{color}' to be rejected.");
        }

        return Task.CompletedTask;
    }

    private static Task ShortcutTargetsAreConstrainedByKind()
    {
        var command = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
        {
            TargetKind = ShortcutTargetKind.Command
        });
        Assert(!Validate(command).IsValid, "Expected command shortcuts to remain disabled.");

        var unsafeWebsite = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
        {
            TargetKind = ShortcutTargetKind.Website,
            Target = "javascript:alert(1)",
            Arguments = null
        });
        Assert(!Validate(unsafeWebsite).IsValid, "Expected non-HTTP website targets to be rejected.");

        foreach (var target in new[] { "http://example.test", "https://example.test/path" })
        {
            var website = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
            {
                TargetKind = ShortcutTargetKind.Website,
                Target = target,
                Arguments = null,
                WorkingDirectory = null
            });
            Assert(Validate(website).IsValid, $"Expected website target '{target}' to be accepted.");
        }

        var websiteWithArguments = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
        {
            TargetKind = ShortcutTargetKind.Website,
            Target = "https://example.test",
            Arguments = "--unsafe"
        });
        Assert(!Validate(websiteWithArguments).IsValid, "Expected website arguments to be rejected.");

        var embeddedNull = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
        {
            Target = "safe.exe\0unsafe"
        });
        Assert(!Validate(embeddedNull).IsValid, "Expected a target containing a null character to be rejected.");
        return Task.CompletedTask;
    }

    private static Task MissingShortcutTargetsAreValidationIssues()
    {
        var library = ReplaceShortcut(CreateLibrary("Editor"), shortcut => shortcut with
        {
            Target = null!
        });

        var validation = Validate(library);

        Assert(!validation.IsValid, "Expected a missing shortcut target to be rejected without throwing.");
        return Task.CompletedTask;
    }

    private static Task ShellAndScriptTargetsAreRejected()
    {
        var unsafeTargets = new (ShortcutTargetKind Kind, string Target)[]
        {
            (ShortcutTargetKind.Application, @"C:\Windows\System32\cmd.exe"),
            (ShortcutTargetKind.Application, @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"),
            (ShortcutTargetKind.Application, @"C:\Tools\pwsh.exe"),
            (ShortcutTargetKind.File, @"C:\Tools\run.cmd"),
            (ShortcutTargetKind.File, @"C:\Tools\run.bat"),
            (ShortcutTargetKind.File, @"C:\Tools\run.ps1")
        };

        foreach (var (kind, target) in unsafeTargets)
        {
            var library = ReplaceShortcut(CreateLibrary("Unsafe"), shortcut => shortcut with
            {
                TargetKind = kind,
                Target = target,
                Arguments = null,
                WorkingDirectory = null
            });
            Assert(!Validate(library).IsValid, $"Expected unsafe target '{target}' to be rejected.");
        }

        foreach (var (kind, target) in new[]
        {
            (ShortcutTargetKind.Application, @"C:\Tools\Editor.exe"),
            (ShortcutTargetKind.Application, @"C:\Links\Editor.lnk"),
            (ShortcutTargetKind.File, @"C:\Documents\Notes.txt")
        })
        {
            var library = ReplaceShortcut(CreateLibrary("Safe"), shortcut => shortcut with
            {
                TargetKind = kind,
                Target = target,
                Arguments = null,
                WorkingDirectory = null
            });
            Assert(Validate(library).IsValid, $"Expected safe target '{target}' to be accepted.");
        }

        return Task.CompletedTask;
    }

    private static Task AssetPathsStayWithinManagedRoot()
    {
        var managedRoot = Path.Combine(Path.GetTempPath(), "DesktopFolders.Core.Tests", "managed-assets");
        var valid = CreateLibrary("Editor");
        Assert(
            LibraryValidator.Validate(valid, managedRoot).IsValid,
            "Expected relative managed asset paths to be accepted.");

        var outsideRoot = Path.GetFullPath(Path.Combine(managedRoot, "..", "outside.png"));
        var cases = new Func<DesktopLibrary, DesktopLibrary>[]
        {
            library => ReplaceChildFolder(library, folder => folder with
            {
                Style = folder.Style with { ClosedIconAssetPath = outsideRoot }
            }),
            library => ReplaceChildFolder(library, folder => folder with
            {
                Style = folder.Style with { BackgroundImageAssetPath = "..\\outside.png" }
            }),
            library => ReplaceShortcut(library, shortcut => shortcut with
            {
                Style = shortcut.Style with { IconPath = outsideRoot }
            })
        };

        foreach (var mutate in cases)
        {
            Assert(
                !LibraryValidator.Validate(mutate(CreateLibrary("Editor")), managedRoot).IsValid,
                "Expected an asset path outside the managed root to be rejected.");
        }

        return Task.CompletedTask;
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

    private static LibraryValidationResult Validate(DesktopLibrary library) =>
        LibraryValidator.Validate(library, Path.Combine(Path.GetTempPath(), "DesktopFolders.Core.Tests", "managed-assets"));

    private static JsonLibraryStore CreateStore(string directory) =>
        new(Path.Combine(directory, "managed-assets"));

    private static void AssertHasLimitIssue(DesktopLibrary library, string message)
    {
        var validation = Validate(library);
        Assert(
            validation.Issues.Any(issue => issue.Code == LibraryValidationCode.LimitExceeded),
            message);
    }

    private static DesktopLibrary ReplaceChildFolder(
        DesktopLibrary library,
        Func<FolderDefinition, FolderDefinition> replace)
    {
        var index = library.Folders.FindIndex(folder => folder.Id != library.RootFolderId);
        library.Folders[index] = replace(library.Folders[index]);
        return library;
    }

    private static DesktopLibrary ReplaceShortcut(
        DesktopLibrary library,
        Func<ShortcutDefinition, ShortcutDefinition> replace)
    {
        library.Shortcuts[0] = replace(library.Shortcuts[0]);
        return library;
    }

    private static void ReplaceOnlyPlacement(
        DesktopLibrary library,
        Func<FolderItemPlacement, FolderItemPlacement> replace)
    {
        var folder = library.Folders.Single(candidate =>
            candidate.Layout.Items.Any(item => item.Kind == LibraryItemKind.Shortcut));
        folder.Layout.Items[0] = replace(folder.Layout.Items[0]);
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

    private static async Task<TException> AssertThrowsAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException exception)
        {
            return exception;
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
