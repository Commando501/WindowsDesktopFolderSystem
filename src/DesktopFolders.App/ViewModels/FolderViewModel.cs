using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Media;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.ViewModels;

public enum FolderLayoutMode
{
    Grid,
    Freeform
}

public sealed class FolderViewModel : DesktopItemViewModel
{
    private Brush _tileBrush;
    private Brush _secondaryBrush;
    private Brush _titleBrush;
    private Brush _panelBrush;
    private FolderLayoutMode _layoutMode;
    private int _paletteIndex;

    public FolderViewModel(
        Guid id,
        string name,
        string glyph,
        FolderPalette palette,
        FolderLayoutMode layoutMode = FolderLayoutMode.Grid,
        double x = 20,
        double y = 20,
        int layoutColumns = 4,
        double iconSize = 64,
        string? closedIconAssetPath = null,
        string? backgroundImageAssetPath = null,
        double backgroundOpacity = 1)
        : base(id, name, DesktopItemKind.Folder, glyph, palette.TileBrush, x, y)
    {
        _tileBrush = palette.TileBrush;
        _secondaryBrush = palette.SecondaryBrush;
        _titleBrush = palette.TitleBrush;
        _panelBrush = palette.PanelBrush;
        BackdropGlyph = palette.BackdropGlyph;
        _layoutMode = layoutMode;
        LayoutColumns = layoutColumns;
        IconSize = iconSize;
        ClosedIconAssetPath = closedIconAssetPath;
        BackgroundImageAssetPath = backgroundImageAssetPath;
        BackgroundOpacity = backgroundOpacity;
        Children.CollectionChanged += ChildrenChanged;
    }

    public ObservableCollection<DesktopItemViewModel> Children { get; } = [];

    public override string Detail => $"{Children.Count} {(Children.Count == 1 ? "item" : "items")}";

    public Brush TileBrush
    {
        get => _tileBrush;
        private set => SetProperty(ref _tileBrush, value);
    }

    public Brush SecondaryBrush
    {
        get => _secondaryBrush;
        private set => SetProperty(ref _secondaryBrush, value);
    }

    public Brush TitleBrush
    {
        get => _titleBrush;
        private set => SetProperty(ref _titleBrush, value);
    }

    public Brush PanelBrush
    {
        get => _panelBrush;
        private set => SetProperty(ref _panelBrush, value);
    }

    public string BackdropGlyph { get; private set; }

    public int LayoutColumns { get; }

    public double IconSize { get; }

    public string? ClosedIconAssetPath { get; }

    public string? BackgroundImageAssetPath { get; }

    public double BackgroundOpacity { get; }

    public FolderLayoutMode LayoutMode
    {
        get => _layoutMode;
        set
        {
            if (SetProperty(ref _layoutMode, value))
            {
                OnPropertyChanged(nameof(IsGridLayout));
                OnPropertyChanged(nameof(IsFreeformLayout));
            }
        }
    }

    public bool IsGridLayout => LayoutMode == FolderLayoutMode.Grid;

    public bool IsFreeformLayout => LayoutMode == FolderLayoutMode.Freeform;

    public void CyclePalette()
    {
        _paletteIndex = (_paletteIndex + 1) % FolderPalette.Presets.Count;
        var palette = FolderPalette.Presets[_paletteIndex];
        TileBrush = palette.TileBrush;
        SecondaryBrush = palette.SecondaryBrush;
        TitleBrush = palette.TitleBrush;
        PanelBrush = palette.PanelBrush;
        BackdropGlyph = palette.BackdropGlyph;
        OnPropertyChanged(nameof(BackdropGlyph));
    }

    private void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e) => OnPropertyChanged(nameof(Detail));
}

public sealed record FolderPalette(
    Brush TileBrush,
    Brush SecondaryBrush,
    Brush TitleBrush,
    Brush PanelBrush,
    string BackdropGlyph)
{
    public static IReadOnlyList<FolderPalette> Presets { get; } =
    [
        Create("#7C5CFC", "#A78BFA", "#FFF9FF", "#EF171329", "✦"),
        Create("#1D9E86", "#5EEAD4", "#ECFEF9", "#EC0B2322", "⌁"),
        Create("#E45C82", "#FDA4AF", "#FFF1F4", "#EC2B111D", "◌"),
        Create("#E28A3B", "#F8C46D", "#FFF7E9", "#EC271B0F", "◇")
    ];

    public static FolderPalette At(int index) => Presets[Math.Abs(index) % Presets.Count];

    public static FolderPalette FromStyle(FolderVisualStyle style, int fallbackIndex)
    {
        try
        {
            return Create(
                style.BackgroundColor,
                style.BackgroundColor,
                style.LabelColor,
                style.BackgroundColor,
                "F");
        }
        catch (FormatException)
        {
            return At(fallbackIndex);
        }
    }

    public static string ToColorString(Brush brush, string fallback) => brush is SolidColorBrush solid
        ? $"#{solid.Color.A:X2}{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}"
        : fallback;

    private static FolderPalette Create(string tile, string secondary, string title, string panel, string glyph) =>
        new(
            FrozenSolid(tile),
            FrozenSolid(secondary),
            FrozenSolid(title),
            CreatePanelBrush(panel, tile),
            glyph);

    private static SolidColorBrush FrozenSolid(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush CreatePanelBrush(string baseColor, string glowColor)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new System.Windows.Point(0, 0),
            EndPoint = new System.Windows.Point(1, 1)
        };
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(baseColor), 0));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#F20B0E18"), 0.58));
        brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(glowColor), 1));
        brush.Freeze();
        return brush;
    }
}
