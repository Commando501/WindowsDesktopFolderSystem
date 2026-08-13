using System.Windows.Media;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.ViewModels;

public enum DesktopItemKind
{
    Shortcut,
    Folder
}

public class DesktopItemViewModel : ViewModelBase
{
    private double _x;
    private double _y;

    public DesktopItemViewModel(
        Guid id,
        string name,
        DesktopItemKind kind,
        string glyph,
        Brush accentBrush,
        double x = 20,
        double y = 20,
        ShortcutTargetKind targetKind = ShortcutTargetKind.Application,
        string? target = null,
        string? arguments = null,
        string? workingDirectory = null,
        string? iconPath = null,
        string labelColor = "#FFFFFFFF")
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("An item ID is required.", nameof(id));
        }

        Id = id;
        Name = string.IsNullOrWhiteSpace(name) ? "Untitled" : name.Trim();
        Kind = kind;
        Glyph = glyph;
        AccentBrush = accentBrush;
        _x = Math.Max(0, x);
        _y = Math.Max(0, y);
        TargetKind = targetKind;
        Target = target;
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
        IconPath = iconPath;
        LabelColor = labelColor;
    }

    public Guid Id { get; }

    public string Name { get; }

    public DesktopItemKind Kind { get; }

    public bool IsFolder => Kind == DesktopItemKind.Folder;

    public string Glyph { get; }

    public Brush AccentBrush { get; }

    public ShortcutTargetKind TargetKind { get; }

    public string? Target { get; }

    public string? Arguments { get; }

    public string? WorkingDirectory { get; }

    public string? IconPath { get; }

    public string LabelColor { get; }

    public virtual string Detail => TargetKind switch
    {
        ShortcutTargetKind.Website => "Website",
        ShortcutTargetKind.Folder => "Folder shortcut",
        ShortcutTargetKind.File => "File shortcut",
        ShortcutTargetKind.Command => "Command (disabled)",
        _ => "Application"
    };

    public double X
    {
        get => _x;
        set => SetProperty(ref _x, Math.Max(0, value));
    }

    public double Y
    {
        get => _y;
        set => SetProperty(ref _y, Math.Max(0, value));
    }
}
