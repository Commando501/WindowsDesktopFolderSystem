using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopFolders.App.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private FolderViewModel? _currentFolder;
    private bool _isEditMode;
    private int _folderSequence = 1;
    private int _shortcutSequence = 1;
    private string _statusMessage = "Ready";

    public MainWindowViewModel()
    {
        OpenFolderCommand = new RelayCommand(OpenFolderFromParameter);
        ActivateItemCommand = new RelayCommand(ActivateItem);
        NavigateBreadcrumbCommand = new RelayCommand(NavigateToBreadcrumb);
        BackCommand = new RelayCommand(GoBack, () => Breadcrumbs.Count > 1);
        CloseFolderCommand = new RelayCommand(CloseFolder);
        ToggleEditModeCommand = new RelayCommand(() => IsEditMode = !IsEditMode);
        UseGridCommand = new RelayCommand(() => SetLayout(FolderLayoutMode.Grid));
        UseFreeformCommand = new RelayCommand(() => SetLayout(FolderLayoutMode.Freeform));
        AddFolderCommand = new RelayCommand(AddFolder);
        AddShortcutCommand = new RelayCommand(AddShortcut);
        CycleThemeCommand = new RelayCommand(CycleTheme);

        SeedSamples();
        OpenFolder(DesktopFolders[0]);
    }

    public ObservableCollection<FolderViewModel> DesktopFolders { get; } = [];

    public ObservableCollection<FolderViewModel> Breadcrumbs { get; } = [];

    public FolderViewModel? CurrentFolder
    {
        get => _currentFolder;
        private set
        {
            if (SetProperty(ref _currentFolder, value))
            {
                OnPropertyChanged(nameof(IsFolderOpen));
            }
        }
    }

    public bool IsFolderOpen => CurrentFolder is not null;

    public bool IsEditMode
    {
        get => _isEditMode;
        set
        {
            if (SetProperty(ref _isEditMode, value))
            {
                StatusMessage = value
                    ? "Edit mode — use the handles to arrange free-form items"
                    : "Layout locked";
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public ICommand OpenFolderCommand { get; }

    public ICommand ActivateItemCommand { get; }

    public ICommand NavigateBreadcrumbCommand { get; }

    public RelayCommand BackCommand { get; }

    public ICommand CloseFolderCommand { get; }

    public ICommand ToggleEditModeCommand { get; }

    public ICommand UseGridCommand { get; }

    public ICommand UseFreeformCommand { get; }

    public ICommand AddFolderCommand { get; }

    public ICommand AddShortcutCommand { get; }

    public ICommand CycleThemeCommand { get; }

    private void OpenFolderFromParameter(object? parameter)
    {
        if (parameter is FolderViewModel folder)
        {
            OpenFolder(folder);
        }
    }

    private void OpenFolder(FolderViewModel folder)
    {
        var existingIndex = Breadcrumbs.IndexOf(folder);
        if (existingIndex >= 0)
        {
            TrimBreadcrumbsAfter(existingIndex);
        }
        else
        {
            if (DesktopFolders.Contains(folder))
            {
                Breadcrumbs.Clear();
            }

            Breadcrumbs.Add(folder);
        }

        CurrentFolder = folder;
        BackCommand.RaiseCanExecuteChanged();
        StatusMessage = $"Opened {folder.Name}";
    }

    private void ActivateItem(object? parameter)
    {
        switch (parameter)
        {
            case FolderViewModel folder:
                OpenFolder(folder);
                break;
            case DesktopItemViewModel shortcut:
                StatusMessage = $"Prototype launch: {shortcut.Name}";
                break;
        }
    }

    private void NavigateToBreadcrumb(object? parameter)
    {
        if (parameter is not FolderViewModel folder)
        {
            return;
        }

        var index = Breadcrumbs.IndexOf(folder);
        if (index < 0)
        {
            return;
        }

        TrimBreadcrumbsAfter(index);
        CurrentFolder = folder;
        BackCommand.RaiseCanExecuteChanged();
        StatusMessage = $"Back to {folder.Name}";
    }

    private void GoBack()
    {
        if (Breadcrumbs.Count <= 1)
        {
            return;
        }

        Breadcrumbs.RemoveAt(Breadcrumbs.Count - 1);
        CurrentFolder = Breadcrumbs[^1];
        BackCommand.RaiseCanExecuteChanged();
        StatusMessage = $"Back to {CurrentFolder.Name}";
    }

    private void CloseFolder()
    {
        Breadcrumbs.Clear();
        CurrentFolder = null;
        BackCommand.RaiseCanExecuteChanged();
        StatusMessage = "Folder panel closed";
    }

    private void SetLayout(FolderLayoutMode mode)
    {
        if (CurrentFolder is null)
        {
            return;
        }

        CurrentFolder.LayoutMode = mode;
        StatusMessage = mode == FolderLayoutMode.Grid ? "Grid layout" : "Free-form layout";
    }

    private void AddFolder()
    {
        if (CurrentFolder is null)
        {
            return;
        }

        var index = CurrentFolder.Children.Count;
        var folder = new FolderViewModel(
            $"New folder {_folderSequence++}",
            "▦",
            FolderPalette.At(index + 1),
            x: 28 + (index % 4) * 126,
            y: 30 + (index / 4) * 122);
        CurrentFolder.Children.Add(folder);
        StatusMessage = $"Added {folder.Name}";
    }

    private void AddShortcut()
    {
        if (CurrentFolder is null)
        {
            return;
        }

        var index = CurrentFolder.Children.Count;
        var shortcut = Shortcut(
            $"New shortcut {_shortcutSequence++}",
            "↗",
            index % 2 == 0 ? "#4CC2FF" : "#FFB86B",
            28 + (index % 4) * 126,
            30 + (index / 4) * 122);
        CurrentFolder.Children.Add(shortcut);
        StatusMessage = $"Added {shortcut.Name}";
    }

    private void CycleTheme()
    {
        CurrentFolder?.CyclePalette();
        StatusMessage = "Folder style changed";
    }

    private void TrimBreadcrumbsAfter(int index)
    {
        while (Breadcrumbs.Count > index + 1)
        {
            Breadcrumbs.RemoveAt(Breadcrumbs.Count - 1);
        }
    }

    private void SeedSamples()
    {
        var work = new FolderViewModel("Work", "W", FolderPalette.At(0));
        var references = new FolderViewModel("References", "R", FolderPalette.At(1));
        references.Children.Add(Shortcut("API notes", "≡", "#57D2BA", 32, 42));
        references.Children.Add(Shortcut("Design brief", "◆", "#85A7FF", 180, 112));
        work.Children.Add(Shortcut("Visual Studio", "⌁", "#8B7CFF", 34, 36));
        work.Children.Add(Shortcut("Terminal", ">_", "#55DDAA", 182, 52));
        work.Children.Add(references);
        work.Children.Add(Shortcut("Daily board", "✓", "#FFB86B", 112, 196));

        var create = new FolderViewModel("Create", "✦", FolderPalette.At(2), FolderLayoutMode.Freeform);
        var inspiration = new FolderViewModel("Inspiration", "◇", FolderPalette.At(3), x: 328, y: 60);
        inspiration.Children.Add(Shortcut("Moodboard", "◫", "#FFB86B"));
        create.Children.Add(Shortcut("Figma", "F", "#FF7896", 38, 42));
        create.Children.Add(Shortcut("Photos", "◉", "#A78BFA", 188, 146));
        create.Children.Add(inspiration);
        create.Children.Add(Shortcut("Music", "♫", "#58D6C7", 72, 256));

        var play = new FolderViewModel("Play", "▶", FolderPalette.At(3));
        play.Children.Add(Shortcut("Steam", "S", "#75A7FF"));
        play.Children.Add(Shortcut("Game Pass", "X", "#65D88B"));
        play.Children.Add(Shortcut("Screenshots", "▣", "#FFB86B"));

        DesktopFolders.Add(work);
        DesktopFolders.Add(create);
        DesktopFolders.Add(play);
    }

    private static DesktopItemViewModel Shortcut(
        string name,
        string glyph,
        string color,
        double x = 20,
        double y = 20) =>
        new(name, DesktopItemKind.Shortcut, glyph, BrushFrom(color), x, y);

    private static Brush BrushFrom(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
