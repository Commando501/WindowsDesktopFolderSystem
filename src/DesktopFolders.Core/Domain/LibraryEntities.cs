namespace DesktopFolders.Core.Domain;

public enum FolderLayoutMode
{
    Grid,
    Freeform
}

public enum LibraryItemKind
{
    Folder,
    Shortcut
}

public enum ShortcutTargetKind
{
    Application,
    File,
    Folder,
    Website,
    Command
}

public sealed record FolderDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; init; } = string.Empty;

    public FolderLayout Layout { get; init; } = new();

    public FolderVisualStyle Style { get; init; } = new();
}

public sealed record ShortcutDefinition
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Name { get; init; } = string.Empty;

    public ShortcutTargetKind TargetKind { get; init; } = ShortcutTargetKind.Application;

    public string Target { get; init; } = string.Empty;

    public string? Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public ShortcutVisualStyle Style { get; init; } = new();
}

public sealed record FolderLayout
{
    public FolderLayoutMode Mode { get; init; } = FolderLayoutMode.Grid;

    public int Columns { get; init; } = 4;

    public double IconSize { get; init; } = 64;

    public List<FolderItemPlacement> Items { get; init; } = [];
}

/// <summary>
/// Places a normalized folder or shortcut within one folder. Order is stable for
/// grid layout and acts as z/order metadata for free-form layout.
/// </summary>
public sealed record FolderItemPlacement
{
    public LibraryItemKind Kind { get; init; }

    public Guid TargetId { get; init; }

    public int Order { get; init; }

    public double X { get; init; }

    public double Y { get; init; }
}

public sealed record FolderVisualStyle
{
    public string? ClosedIconAssetPath { get; init; }

    public string LabelColor { get; init; } = "#FFFFFFFF";

    public string BackgroundColor { get; init; } = "#E6202020";

    public string? BackgroundImageAssetPath { get; init; }

    public double BackgroundOpacity { get; init; } = 1;
}

public sealed record ShortcutVisualStyle
{
    public string? IconPath { get; init; }

    public string LabelColor { get; init; } = "#FFFFFFFF";
}
