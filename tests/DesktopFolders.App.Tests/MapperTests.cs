using DesktopFolders.App.Services;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Tests;

internal static class MapperTests
{
    public static Task RoundTripsEditableFields()
    {
        var source = CreateLibrary();
        var graph = LibraryViewModelMapper.ToViewModels(source);
        var folder = graph.FoldersById[FolderId];
        folder.LayoutMode = DesktopFolders.App.ViewModels.FolderLayoutMode.Grid;
        folder.Children.Single().X = 101;
        folder.Children.Single().Y = 202;
        folder.CyclePalette();

        var result = LibraryViewModelMapper.ToLibrary(graph.RootFolderId, graph.FoldersById.Values);
        var persistedFolder = result.Folders.Single(item => item.Id == FolderId);
        var persistedShortcut = result.Shortcuts.Single(item => item.Id == ShortcutId);
        var placement = persistedFolder.Layout.Items.Single();

        TestSupport.Assert(
            persistedFolder.Layout.Mode == DesktopFolders.Core.Domain.FolderLayoutMode.Grid,
            "Layout mode was not persisted.");
        TestSupport.Assert(
            persistedFolder.Layout.Columns == 3 && persistedFolder.Layout.IconSize == 72,
            "Layout settings changed.");
        TestSupport.Assert(placement.X == 101 && placement.Y == 202, "Coordinates were not persisted.");
        TestSupport.Assert(persistedFolder.Style.ClosedIconAssetPath == "folder.png", "Folder asset path changed.");
        TestSupport.Assert(persistedFolder.Style.BackgroundImageAssetPath == "background.png", "Background asset changed.");
        TestSupport.Assert(persistedFolder.Style.BackgroundOpacity == 0.75, "Background opacity changed.");
        TestSupport.Assert(persistedShortcut.Target == @"C:LinksEditor.lnk", "Shortcut target changed.");
        TestSupport.Assert(persistedShortcut.Arguments == "--separate-value", "Arguments changed.");
        TestSupport.Assert(persistedShortcut.WorkingDirectory == @"C:Work", "Working directory changed.");
        TestSupport.Assert(persistedShortcut.Style.IconPath == "editor.png", "Icon path changed.");
        return Task.CompletedTask;
    }

    public static Task PreservesUnplacedShortcuts()
    {
        var source = CreateLibrary();
        var unplacedId = Guid.Parse("40000000-0000-0000-0000-000000000004");
        source.Shortcuts.Add(new()
        {
            Id = unplacedId,
            Name = "Unplaced editor",
            TargetKind = ShortcutTargetKind.Application,
            Target = @"C:\Tools\UnplacedEditor.exe",
            Arguments = "--safe"
        });

        var graph = LibraryViewModelMapper.ToViewModels(source);
        var result = LibraryViewModelMapper.ToLibrary(
            graph.RootFolderId,
            graph.FoldersById.Values,
            graph.ShortcutsById.Values);

        var preserved = result.Shortcuts.SingleOrDefault(item => item.Id == unplacedId);
        TestSupport.Assert(preserved is not null, "An unplaced shortcut was dropped from the snapshot.");
        TestSupport.Assert(
            preserved!.Target == @"C:\Tools\UnplacedEditor.exe" && preserved.Arguments == "--safe",
            "An unplaced shortcut changed while being preserved.");
        return Task.CompletedTask;
    }

    private static readonly Guid RootId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid FolderId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid ShortcutId = Guid.Parse("30000000-0000-0000-0000-000000000003");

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
                    Items = [new() { Kind = LibraryItemKind.Folder, TargetId = FolderId, Order = 0 }]
                }
            },
            new()
            {
                Id = FolderId,
                Name = "Work",
                Layout = new()
                {
                    Mode = DesktopFolders.Core.Domain.FolderLayoutMode.Freeform,
                    Columns = 3,
                    IconSize = 72,
                    Items = [new() { Kind = LibraryItemKind.Shortcut, TargetId = ShortcutId, Order = 0, X = 24, Y = 48 }]
                },
                Style = new()
                {
                    ClosedIconAssetPath = "folder.png",
                    LabelColor = "#FFAABBCC",
                    BackgroundColor = "#DD112233",
                    BackgroundImageAssetPath = "background.png",
                    BackgroundOpacity = 0.75
                }
            }
        ],
        Shortcuts =
        [
            new()
            {
                Id = ShortcutId,
                Name = "Editor link",
                TargetKind = ShortcutTargetKind.Application,
                Target = @"C:LinksEditor.lnk",
                Arguments = "--separate-value",
                WorkingDirectory = @"C:Work",
                Style = new() { IconPath = "editor.png", LabelColor = "#FF010203" }
            }
        ]
    };
}
