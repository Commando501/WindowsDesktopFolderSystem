using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Tests;

internal static class LibraryEditingTests
{
    private static readonly Guid RootId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid FolderId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid ShortcutId = Guid.Parse("30000000-0000-0000-0000-000000000003");
    private static readonly Guid UnplacedShortcutId = Guid.Parse("40000000-0000-0000-0000-000000000004");

    public static Task CreatesFoldersInTheActiveContainer()
    {
        var viewModel = CreateViewModel();
        var existingTopLevel = viewModel.DesktopFolders.Single();
        var changeNotifications = 0;
        viewModel.LibraryChanged += (_, _) => changeNotifications++;

        viewModel.CloseFolderCommand.Execute(null);
        viewModel.AddFolderCommand.Execute(null);

        var topLevelFolder = viewModel.DesktopFolders.Single(folder => folder.Id != existingTopLevel.Id);
        var afterTopLevelCreate = viewModel.CreateSnapshot();
        var root = afterTopLevelCreate.Folders.Single(folder => folder.Id == afterTopLevelCreate.RootFolderId);
        TestSupport.Assert(
            root.Layout.Items.Any(item => item.Kind == LibraryItemKind.Folder && item.TargetId == topLevelFolder.Id),
            "Adding a folder with no open folder did not create a top-level placement.");

        viewModel.OpenFolderCommand.Execute(existingTopLevel);
        viewModel.AddFolderCommand.Execute(null);

        var nestedFolder = existingTopLevel.Children.OfType<FolderViewModel>().Single();
        var afterNestedCreate = viewModel.CreateSnapshot();
        var persistedParent = afterNestedCreate.Folders.Single(folder => folder.Id == existingTopLevel.Id);
        TestSupport.Assert(
            persistedParent.Layout.Items.Any(item => item.Kind == LibraryItemKind.Folder && item.TargetId == nestedFolder.Id),
            "Adding a folder with an open folder did not create a nested placement.");

        var topLevelCommand = typeof(MainWindowViewModel).GetProperty("AddTopLevelFolderCommand")?.GetValue(viewModel) as System.Windows.Input.ICommand;
        TestSupport.Assert(topLevelCommand is not null, "A dedicated top-level folder command is unavailable while a folder is open.");
        topLevelCommand!.Execute(null);
        var afterDedicatedTopLevelCreate = viewModel.CreateSnapshot();
        TestSupport.Assert(
            afterDedicatedTopLevelCreate.Folders.Single(folder => folder.Id == RootId).Layout.Items.Count(item => item.Kind == LibraryItemKind.Folder) == 3,
            "The dedicated top-level action created a nested folder instead.");
        TestSupport.Assert(changeNotifications >= 2, "Folder creation did not flow through LibraryChanged persistence notifications.");

        return Task.CompletedTask;
    }

    public static Task RenamesItemsAndSafelyEditsShortcuts()
    {
        var viewModel = CreateViewModel();
        var folder = viewModel.DesktopFolders.Single();
        var shortcut = folder.Children.Single(item => item.Id == ShortcutId);
        var changeNotifications = 0;
        viewModel.LibraryChanged += (_, _) => changeNotifications++;

        var renamedFolder = viewModel.TryRenameItem(folder, "  Renamed projects  ");
        var renamedShortcut = viewModel.TryRenameItem(shortcut, "  Safe website  ");
        var acceptedEdit = viewModel.TryEditShortcut(
            shortcut,
            new ShortcutDefinition
            {
                Id = ShortcutId,
                Name = "Safe website",
                TargetKind = ShortcutTargetKind.Website,
                Target = "https://example.test/docs"
            });

        TestSupport.Assert(renamedFolder && renamedShortcut && acceptedEdit, "A valid rename or shortcut edit was rejected.");
        var edited = viewModel.CreateSnapshot();
        TestSupport.Assert(
            edited.Folders.Single(item => item.Id == FolderId).Name == "Renamed projects",
            "The folder rename was not trimmed and persisted.");
        var editedShortcut = edited.Shortcuts.Single(item => item.Id == ShortcutId);
        TestSupport.Assert(
            editedShortcut.Name == "Safe website"
            && editedShortcut.TargetKind == ShortcutTargetKind.Website
            && editedShortcut.Target == "https://example.test/docs",
            "The safe shortcut edit was not persisted as one definition.");

        var rejectedEdit = viewModel.TryEditShortcut(
            shortcut,
            editedShortcut with
            {
                TargetKind = ShortcutTargetKind.Command,
                Target = "whoami"
            });

        TestSupport.Assert(!rejectedEdit, "An arbitrary command shortcut edit was accepted.");
        TestSupport.Assert(
            viewModel.CreateSnapshot().Shortcuts.Single(item => item.Id == ShortcutId).Target == "https://example.test/docs",
            "A rejected shortcut edit changed the persisted definition.");
        TestSupport.Assert(changeNotifications >= 3, "Accepted item edits did not flow through LibraryChanged persistence notifications.");

        return Task.CompletedTask;
    }

    public static Task RejectsOversizedShortcutFieldsWithoutChangingSnapshot()
    {
        var viewModel = CreateViewModel();
        var shortcut = viewModel.DesktopFolders.Single().Children.Single(item => item.Id == ShortcutId);
        var original = viewModel.CreateSnapshot().Shortcuts.Single(item => item.Id == ShortcutId);
        var oversizedReplacements = new[]
        {
            original with { Target = new string('t', LibraryLimits.MaxTargetLength + 1) },
            original with { Arguments = new string('a', LibraryLimits.MaxArgumentsLength + 1) },
            original with { WorkingDirectory = new string('w', LibraryLimits.MaxWorkingDirectoryLength + 1) }
        };

        foreach (var replacement in oversizedReplacements)
        {
            TestSupport.Assert(!viewModel.TryEditShortcut(shortcut, replacement), "An oversized shortcut field was accepted.");
            var afterRejection = viewModel.CreateSnapshot().Shortcuts.Single(item => item.Id == ShortcutId);
            TestSupport.Assert(
                afterRejection.Target == original.Target
                && afterRejection.Arguments == original.Arguments
                && afterRejection.WorkingDirectory == original.WorkingDirectory,
                "Rejecting an oversized shortcut field changed the live library snapshot.");
        }

        return Task.CompletedTask;
    }

    public static Task RemovesLibraryStructureOnlyAfterConfirmation()
    {
        var viewModel = CreateViewModel();
        var folder = viewModel.DesktopFolders.Single();
        var initialSnapshot = viewModel.CreateSnapshot();
        var changeNotifications = 0;
        viewModel.LibraryChanged += (_, _) => changeNotifications++;

        var canceled = viewModel.TryRemoveItem(folder, _ => false);

        TestSupport.Assert(!canceled, "A canceled folder removal reported success.");
        TestSupport.Assert(
            viewModel.CreateSnapshot().Folders.Count == initialSnapshot.Folders.Count,
            "Canceling removal changed the folder structure.");
        TestSupport.Assert(changeNotifications == 0, "Canceling removal requested persistence.");

        string? confirmation = null;
        var removedFolder = viewModel.TryRemoveItem(
            folder,
            message =>
            {
                confirmation = message;
                return true;
            });

        TestSupport.Assert(removedFolder, "A confirmed folder removal was rejected.");
        var afterFolderRemoval = viewModel.CreateSnapshot();
        TestSupport.Assert(
            afterFolderRemoval.Folders.All(item => item.Id != FolderId)
            && afterFolderRemoval.Folders.Single(item => item.Id == RootId).Layout.Items.All(item => item.TargetId != FolderId),
            "Confirmed folder removal left its library definition or placement behind.");
        TestSupport.Assert(
            afterFolderRemoval.Shortcuts.Any(item => item.Id == ShortcutId)
            && afterFolderRemoval.Folders.SelectMany(item => item.Layout.Items).All(item => item.TargetId != ShortcutId),
            "Removing a non-empty folder did not preserve its shortcut definition as unplaced.");
        TestSupport.Assert(
            confirmation?.Contains("targets", StringComparison.OrdinalIgnoreCase) == true
            && confirmation.Contains("unplaced", StringComparison.OrdinalIgnoreCase),
            "The non-empty folder confirmation did not explain safe target and unplaced-shortcut behavior.");

        viewModel = CreateViewModel();
        folder = viewModel.DesktopFolders.Single();
        var shortcut = folder.Children.Single(item => item.Id == ShortcutId);
        var removedShortcut = viewModel.TryRemoveItem(shortcut, _ => true);
        var afterShortcutRemoval = viewModel.CreateSnapshot();

        TestSupport.Assert(removedShortcut, "A confirmed shortcut removal was rejected.");
        TestSupport.Assert(
            afterShortcutRemoval.Shortcuts.All(item => item.Id != ShortcutId)
            && afterShortcutRemoval.Folders.SelectMany(item => item.Layout.Items).All(item => item.TargetId != ShortcutId),
            "Confirmed shortcut removal left its definition or placement behind.");
        TestSupport.Assert(
            afterShortcutRemoval.Shortcuts.Any(item => item.Id == UnplacedShortcutId),
            "Removing one shortcut discarded another valid unplaced shortcut.");

        return Task.CompletedTask;
    }

    private static MainWindowViewModel CreateViewModel()
    {
        var graph = LibraryViewModelMapper.ToViewModels(CreateLibrary());
        return new MainWindowViewModel(
            graph,
            new ShortcutLauncher(),
            new CancelShortcutCreationService(),
            new ShortcutImportService());
    }

    private static DesktopLibrary CreateLibrary()
    {
        return new()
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
                        Items = [new() { Kind = LibraryItemKind.Shortcut, TargetId = ShortcutId }]
                    }
                }
            ],
            Shortcuts =
            [
                new()
                {
                    Id = ShortcutId,
                    Name = "Editor",
                    TargetKind = ShortcutTargetKind.Application,
                    Target = @"C:\Tools\Editor.exe"
                },
                new()
                {
                    Id = UnplacedShortcutId,
                    Name = "Unplaced",
                    TargetKind = ShortcutTargetKind.File,
                    Target = @"C:\Notes\readme.txt"
                }
            ]
        };
    }

    private sealed class CancelShortcutCreationService : IShortcutCreationService
    {
        public ShortcutDefinition? CreateShortcut() => null;
    }
}
