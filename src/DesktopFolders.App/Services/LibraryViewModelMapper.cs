using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;
using System.Windows.Media;
using CoreLayoutMode = DesktopFolders.Core.Domain.FolderLayoutMode;
using ViewLayoutMode = DesktopFolders.App.ViewModels.FolderLayoutMode;

namespace DesktopFolders.App.Services;

public sealed record LibraryViewModelGraph(
    Guid RootFolderId,
    FolderViewModel RootFolder,
    IReadOnlyDictionary<Guid, FolderViewModel> FoldersById,
    IReadOnlyDictionary<Guid, ShortcutDefinition> ShortcutsById);

public static class LibraryViewModelMapper
{
    public static LibraryViewModelGraph ToViewModels(DesktopLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        var validation = LibraryValidator.Validate(library);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("Cannot display an invalid desktop library.");
        }

        var folderMap = library.Folders
            .Select((folder, index) => new FolderViewModel(
                folder.Id,
                folder.Name,
                GlyphFor(folder.Name, "F"),
                FolderPalette.FromStyle(folder.Style, index),
                ToViewMode(folder.Layout.Mode),
                layoutColumns: folder.Layout.Columns,
                iconSize: folder.Layout.IconSize,
                closedIconAssetPath: folder.Style.ClosedIconAssetPath,
                backgroundImageAssetPath: folder.Style.BackgroundImageAssetPath,
                backgroundOpacity: folder.Style.BackgroundOpacity))
            .ToDictionary(folder => folder.Id);
        var shortcuts = library.Shortcuts.ToDictionary(shortcut => shortcut.Id);

        foreach (var definition in library.Folders)
        {
            var folder = folderMap[definition.Id];
            foreach (var placement in definition.Layout.Items.OrderBy(item => item.Order))
            {
                if (placement.Kind == LibraryItemKind.Folder)
                {
                    var child = folderMap[placement.TargetId];
                    child.X = placement.X;
                    child.Y = placement.Y;
                    folder.Children.Add(child);
                }
                else
                {
                    var shortcut = shortcuts[placement.TargetId];
                    folder.Children.Add(new DesktopItemViewModel(
                        shortcut.Id,
                        shortcut.Name,
                        DesktopItemKind.Shortcut,
                        GlyphFor(shortcut.Name, "↗"),
                        BrushFrom(shortcut.Style.LabelColor, "#FF4CC2FF"),
                        placement.X,
                        placement.Y,
                        shortcut.TargetKind,
                        shortcut.Target,
                        shortcut.Arguments,
                        shortcut.WorkingDirectory,
                        shortcut.Style.IconPath,
                        shortcut.Style.LabelColor));
                }
            }
        }

        return new(library.RootFolderId, folderMap[library.RootFolderId], folderMap, shortcuts);
    }

    public static DesktopLibrary ToLibrary(
        Guid rootFolderId,
        IEnumerable<FolderViewModel> folders,
        IEnumerable<ShortcutDefinition>? preservedShortcuts = null)
    {
        var folderList = folders.DistinctBy(folder => folder.Id).ToList();
        var shortcutsById = (preservedShortcuts ?? [])
            .ToDictionary(shortcut => shortcut.Id);
        foreach (var shortcut in folderList
            .SelectMany(folder => folder.Children)
            .Where(item => item.Kind == DesktopItemKind.Shortcut)
            .DistinctBy(item => item.Id)
            .Select(ToShortcut))
        {
            shortcutsById[shortcut.Id] = shortcut;
        }

        return new()
        {
            RootFolderId = rootFolderId,
            Folders = [.. folderList.Select(ToFolder)],
            Shortcuts = [.. shortcutsById.Values]
        };
    }

    private static FolderDefinition ToFolder(FolderViewModel folder) => new()
    {
        Id = folder.Id,
        Name = folder.Name,
        Layout = new()
        {
            Mode = folder.LayoutMode == ViewLayoutMode.Grid ? CoreLayoutMode.Grid : CoreLayoutMode.Freeform,
            Columns = folder.LayoutColumns,
            IconSize = folder.IconSize,
            Items =
            [
                .. folder.Children.Select((item, order) => new FolderItemPlacement
                {
                    Kind = item.Kind == DesktopItemKind.Folder ? LibraryItemKind.Folder : LibraryItemKind.Shortcut,
                    TargetId = item.Id,
                    Order = order,
                    X = item.X,
                    Y = item.Y
                })
            ]
        },
        Style = new()
        {
            ClosedIconAssetPath = folder.ClosedIconAssetPath,
            LabelColor = FolderPalette.ToColorString(folder.TitleBrush, "#FFFFFFFF"),
            BackgroundColor = FolderPalette.ToColorString(folder.TileBrush, "#E6202020"),
            BackgroundImageAssetPath = folder.BackgroundImageAssetPath,
            BackgroundOpacity = folder.BackgroundOpacity
        }
    };

    private static ShortcutDefinition ToShortcut(DesktopItemViewModel item) => new()
    {
        Id = item.Id,
        Name = item.Name,
        TargetKind = item.TargetKind,
        Target = item.Target ?? string.Empty,
        Arguments = item.Arguments,
        WorkingDirectory = item.WorkingDirectory,
        Style = new() { IconPath = item.IconPath, LabelColor = item.LabelColor }
    };

    private static ViewLayoutMode ToViewMode(CoreLayoutMode mode) =>
        mode == CoreLayoutMode.Grid ? ViewLayoutMode.Grid : ViewLayoutMode.Freeform;

    private static string GlyphFor(string name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name.Trim()[0].ToString().ToUpperInvariant();

    private static Brush BrushFrom(string color, string fallback)
    {
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback));
            brush.Freeze();
            return brush;
        }
    }
}
