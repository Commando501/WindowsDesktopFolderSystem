using System.Windows.Media;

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
        string name,
        DesktopItemKind kind,
        string glyph,
        Brush accentBrush,
        double x = 20,
        double y = 20)
    {
        Name = name;
        Kind = kind;
        Glyph = glyph;
        AccentBrush = accentBrush;
        _x = x;
        _y = y;
    }

    public string Name { get; }

    public DesktopItemKind Kind { get; }

    public bool IsFolder => Kind == DesktopItemKind.Folder;

    public string Glyph { get; }

    public Brush AccentBrush { get; }

    public virtual string Detail => "Shortcut";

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
