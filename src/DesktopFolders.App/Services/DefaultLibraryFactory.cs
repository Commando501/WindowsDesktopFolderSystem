using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public static class DefaultLibraryFactory
{
    public static DesktopLibrary Create()
    {
        var rootId = Guid.NewGuid();
        var workId = Guid.NewGuid();
        var referencesId = Guid.NewGuid();
        var createId = Guid.NewGuid();
        var playId = Guid.NewGuid();
        var notepadId = Guid.NewGuid();
        var githubId = Guid.NewGuid();
        var paintId = Guid.NewGuid();
        var calculatorId = Guid.NewGuid();

        return new()
        {
            RootFolderId = rootId,
            Folders =
            [
                Folder(rootId, "Desktop", FolderLayoutMode.Grid,
                    Place(LibraryItemKind.Folder, workId, 0),
                    Place(LibraryItemKind.Folder, createId, 1),
                    Place(LibraryItemKind.Folder, playId, 2)),
                Folder(workId, "Work", FolderLayoutMode.Grid,
                    Place(LibraryItemKind.Shortcut, notepadId, 0),
                    Place(LibraryItemKind.Folder, referencesId, 1)),
                Folder(referencesId, "References", FolderLayoutMode.Grid,
                    Place(LibraryItemKind.Shortcut, githubId, 0)),
                Folder(createId, "Create", FolderLayoutMode.Freeform,
                    Place(LibraryItemKind.Shortcut, paintId, 0, 36, 42)),
                Folder(playId, "Play", FolderLayoutMode.Grid,
                    Place(LibraryItemKind.Shortcut, calculatorId, 0))
            ],
            Shortcuts =
            [
                Shortcut(notepadId, "Notepad", ShortcutTargetKind.Application, "notepad.exe"),
                Shortcut(githubId, "GitHub", ShortcutTargetKind.Website, "https://github.com"),
                Shortcut(paintId, "Paint", ShortcutTargetKind.Application, "mspaint.exe"),
                Shortcut(calculatorId, "Calculator", ShortcutTargetKind.Application, "calc.exe")
            ]
        };
    }

    private static FolderDefinition Folder(Guid id, string name, FolderLayoutMode mode, params FolderItemPlacement[] items) => new()
    {
        Id = id,
        Name = name,
        Layout = new() { Mode = mode, Items = [.. items] }
    };

    private static FolderItemPlacement Place(LibraryItemKind kind, Guid id, int order, double x = 20, double y = 20) => new()
    {
        Kind = kind,
        TargetId = id,
        Order = order,
        X = x,
        Y = y
    };

    private static ShortcutDefinition Shortcut(Guid id, string name, ShortcutTargetKind kind, string target) => new()
    {
        Id = id,
        Name = name,
        TargetKind = kind,
        Target = target
    };
}
