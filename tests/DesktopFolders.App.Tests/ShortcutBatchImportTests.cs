using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Tests;

internal static class ShortcutBatchImportTests
{
    private static readonly Guid RootId = Guid.Parse("51000000-0000-0000-0000-000000000001");
    private static readonly Guid FolderId = Guid.Parse("52000000-0000-0000-0000-000000000002");
    private static readonly Guid ExistingShortcutId = Guid.Parse("53000000-0000-0000-0000-000000000003");

    public static Task ImportsOneStableValidatedBatch()
    {
        var firstId = Guid.Parse("54000000-0000-0000-0000-000000000004");
        var secondId = Guid.Parse("55000000-0000-0000-0000-000000000005");
        var importService = new StubImportService(new(
        [
            Shortcut(firstId, "Document", ShortcutTargetKind.File, @"C:\Docs\document.txt"),
            Shortcut(secondId, "Website", ShortcutTargetKind.Website, "https://example.com/docs")
        ],
        [
            new("unsupported", "The input is unsupported.")
        ]));
        var viewModel = CreateViewModel(importService);
        var changeNotifications = 0;
        viewModel.LibraryChanged += (_, _) => changeNotifications++;

        var summary = viewModel.ImportShortcuts(
        [
            new(ShortcutImportInputKind.Website, "https://source.example/")
        ]);

        TestSupport.Assert(summary.AddedCount == 2, "The accepted batch count changed.");
        TestSupport.Assert(summary.Rejections.Count == 1, "Classifier rejections were not retained.");
        TestSupport.Assert(changeNotifications == 1, "One import emitted more than one library change.");
        var folder = viewModel.CurrentFolder!;
        TestSupport.Assert(
            folder.Children.Select(item => item.Id).SequenceEqual(
                new[] { ExistingShortcutId, firstId, secondId }),
            "Imported shortcuts did not preserve their stable order.");
        TestSupport.Assert(
            folder.Children[1].X == 154 && folder.Children[1].Y == 30
            && folder.Children[2].X == 280 && folder.Children[2].Y == 30,
            "Imported shortcut coordinates were not deterministic.");

        var snapshot = viewModel.CreateSnapshot();
        var validation = LibraryValidator.Validate(snapshot);
        TestSupport.Assert(
            validation.IsValid,
            $"The imported snapshot was invalid: {string.Join("; ", validation.Issues.Select(issue => issue.Message))}");
        TestSupport.Assert(snapshot.SchemaVersion == 1, "Shortcut import changed the schema version.");
        TestSupport.Assert(
            snapshot.Folders.Single(item => item.Id == FolderId).Layout.Items
                .Select(item => item.TargetId)
                .SequenceEqual(new[] { ExistingShortcutId, firstId, secondId }),
            "The imported placement order did not persist.");
        TestSupport.Assert(
            viewModel.StatusMessage.Contains("2", StringComparison.Ordinal)
            && viewModel.StatusMessage.Contains("1", StringComparison.Ordinal),
            "The import status did not summarize both success and rejection.");
        return Task.CompletedTask;
    }

    public static Task RequiresAnActiveFolderAndSkipsCanonicalDuplicates()
    {
        var firstNewId = Guid.Parse("56000000-0000-0000-0000-000000000006");
        var duplicateNewId = Guid.Parse("57000000-0000-0000-0000-000000000007");
        var importService = new StubImportService(new(
        [
            Shortcut(Guid.NewGuid(), "Existing duplicate", ShortcutTargetKind.Application, @"c:\tools\.\EDITOR.exe"),
            Shortcut(firstNewId, "New document", ShortcutTargetKind.File, @"C:\Docs\new.txt"),
            Shortcut(duplicateNewId, "New duplicate", ShortcutTargetKind.File, @"c:\docs\.\NEW.txt")
        ],
        []));
        var viewModel = CreateViewModel(importService);
        var changeNotifications = 0;
        viewModel.LibraryChanged += (_, _) => changeNotifications++;
        var inputs = new[]
        {
            new ShortcutImportInput(ShortcutImportInputKind.Website, "https://source.example/")
        };

        viewModel.CloseFolderCommand.Execute(null);
        var closedSummary = viewModel.ImportShortcuts(inputs);

        TestSupport.Assert(closedSummary.AddedCount == 0, "A closed folder accepted an import.");
        TestSupport.Assert(closedSummary.Rejections.Count == 1, "A closed folder lacked one bounded rejection.");
        TestSupport.Assert(importService.CallCount == 0, "Targets were classified without an active folder.");
        TestSupport.Assert(changeNotifications == 0, "A rejected closed-folder import requested persistence.");

        viewModel.OpenFolderCommand.Execute(viewModel.DesktopFolders.Single());
        var openSummary = viewModel.ImportShortcuts(inputs);

        TestSupport.Assert(openSummary.AddedCount == 1, "Duplicate filtering changed the accepted count.");
        TestSupport.Assert(openSummary.Rejections.Count == 2, "Canonical duplicates were not both reported.");
        TestSupport.Assert(importService.CallCount == 1, "The active-folder batch was not classified once.");
        TestSupport.Assert(changeNotifications == 1, "The partially accepted batch did not emit one change.");
        TestSupport.Assert(
            viewModel.CurrentFolder!.Children.Count(item => item.Id == firstNewId) == 1,
            "The unique shortcut was not placed exactly once.");
        return Task.CompletedTask;
    }

    public static Task EnforcesAllLibraryCapacityLimits()
    {
        var policy = ShortcutImportCapacityPolicy.Default;

        TestSupport.Assert(
            policy.TryAllow(
                LibraryLimits.MaxShortcuts - 1,
                LibraryLimits.MaxPlacementsPerFolder - 1,
                LibraryLimits.MaxTotalPlacements - 1,
                out _),
            "Capacity rejected a batch before any limit was reached.");
        TestSupport.Assert(
            !policy.TryAllow(
                LibraryLimits.MaxShortcuts,
                0,
                0,
                out var shortcutReason)
            && shortcutReason.Contains("shortcut", StringComparison.OrdinalIgnoreCase),
            "The shortcut-definition limit was not enforced.");
        TestSupport.Assert(
            !policy.TryAllow(
                0,
                LibraryLimits.MaxPlacementsPerFolder,
                0,
                out var folderReason)
            && folderReason.Contains("folder", StringComparison.OrdinalIgnoreCase),
            "The per-folder placement limit was not enforced.");
        TestSupport.Assert(
            !policy.TryAllow(
                0,
                0,
                LibraryLimits.MaxTotalPlacements,
                out var totalReason)
            && totalReason.Contains("library", StringComparison.OrdinalIgnoreCase),
            "The total placement limit was not enforced.");
        return Task.CompletedTask;
    }

    public static Task FormatsBoundedPrivacySafeRejections()
    {
        var summary = new ShortcutImportSummary(
            2,
            Enumerable.Range(0, 7)
                .Select(index => new ShortcutImportRejection(
                    $@"C:\SECRET-PATH-{index}.txt",
                    $"Reason {index}"))
                .ToArray());

        var message = ShortcutImportMessageFormatter.Format(summary);

        TestSupport.Assert(
            message.Contains("Added 2", StringComparison.Ordinal)
            && message.Contains("Skipped 7", StringComparison.Ordinal),
            "The rejection message omitted its aggregate counts.");
        TestSupport.Assert(
            Enumerable.Range(0, 5).All(index => message.Contains($"Reason {index}", StringComparison.Ordinal)),
            "The bounded rejection message omitted an expected reason.");
        TestSupport.Assert(
            !message.Contains("Reason 5", StringComparison.Ordinal)
            && !message.Contains("SECRET-PATH", StringComparison.Ordinal)
            && message.Contains("2 more", StringComparison.Ordinal),
            "The rejection message was unbounded or exposed target values.");
        return Task.CompletedTask;
    }

    private static MainWindowViewModel CreateViewModel(IShortcutImportService importService)
    {
        var graph = LibraryViewModelMapper.ToViewModels(CreateLibrary());
        return new MainWindowViewModel(
            graph,
            new ShortcutLauncher(),
            new CancelShortcutCreationService(),
            importService);
    }

    private static DesktopLibrary CreateLibrary() => new()
    {
        RootFolderId = RootId,
        Folders =
        [
            new()
            {
                Id = RootId,
                Name = "Desktop",
                Layout = new()
                {
                    Items = [new() { Kind = LibraryItemKind.Folder, TargetId = FolderId }]
                }
            },
            new()
            {
                Id = FolderId,
                Name = "Projects",
                Layout = new()
                {
                    Items = [new() { Kind = LibraryItemKind.Shortcut, TargetId = ExistingShortcutId }]
                }
            }
        ],
        Shortcuts =
        [
            Shortcut(
                ExistingShortcutId,
                "Editor",
                ShortcutTargetKind.Application,
                @"C:\Tools\Editor.exe")
        ]
    };

    private static ShortcutDefinition Shortcut(
        Guid id,
        string name,
        ShortcutTargetKind kind,
        string target) => new()
    {
        Id = id,
        Name = name,
        TargetKind = kind,
        Target = target
    };

    private sealed class StubImportService(ShortcutImportBatch result) : IShortcutImportService
    {
        public int CallCount { get; private set; }

        public ShortcutImportBatch Import(IReadOnlyList<ShortcutImportInput> inputs)
        {
            CallCount++;
            return result;
        }
    }

    private sealed class CancelShortcutCreationService : IShortcutCreationService
    {
        public ShortcutDefinition? CreateShortcut() => null;
    }
}
