using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using DesktopFolders.App.Services;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly Guid _rootFolderId;
    private readonly Dictionary<Guid, FolderViewModel> _foldersById;
    private readonly Dictionary<Guid, ShortcutDefinition> _shortcutsById;
    private readonly ShortcutLauncher _shortcutLauncher;
    private readonly IShortcutCreationService _shortcutCreationService;
    private FolderViewModel? _currentFolder;
    private bool _isEditMode;
    private int _folderSequence = 1;
    private string _statusMessage;
    private string _updateStatusMessage;

    public MainWindowViewModel(
        LibraryViewModelGraph graph,
        ShortcutLauncher shortcutLauncher,
        IShortcutCreationService shortcutCreationService,
        string initialStatus = "Ready",
        string initialUpdateStatus = "Checking for updates…")
    {
        ArgumentNullException.ThrowIfNull(graph);
        _rootFolderId = graph.RootFolderId;
        _foldersById = graph.FoldersById.ToDictionary(pair => pair.Key, pair => pair.Value);
        _shortcutsById = graph.ShortcutsById.ToDictionary(pair => pair.Key, pair => pair.Value);
        _shortcutLauncher = shortcutLauncher;
        _shortcutCreationService = shortcutCreationService;
        _statusMessage = initialStatus;
        _updateStatusMessage = initialUpdateStatus;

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

        foreach (var folder in graph.RootFolder.Children.OfType<FolderViewModel>())
        {
            DesktopFolders.Add(folder);
        }
        foreach (var folder in _foldersById.Values)
        {
            SubscribeFolder(folder);
        }
        if (DesktopFolders.Count > 0)
        {
            OpenFolder(DesktopFolders[0]);
        }
    }

    public event EventHandler? LibraryChanged;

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

    public string UpdateStatusMessage
    {
        get => _updateStatusMessage;
        private set => SetProperty(ref _updateStatusMessage, value);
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

    public DesktopLibrary CreateSnapshot() =>
        LibraryViewModelMapper.ToLibrary(_rootFolderId, _foldersById.Values, _shortcutsById.Values);

    public void ReportPersistenceFailure() =>
        StatusMessage = "Changes could not be saved. Your existing library was left intact.";

    public void ReportUpdateStatus(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        UpdateStatusMessage = message;
    }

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
        if (parameter is FolderViewModel folder)
        {
            OpenFolder(folder);
            return;
        }
        if (parameter is DesktopItemViewModel shortcut)
        {
            StatusMessage = _shortcutLauncher.Launch(shortcut).Message;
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
            Guid.NewGuid(),
            $"New folder {_folderSequence++}",
            "▦",
            FolderPalette.At(index + 1),
            x: 28 + (index % 4) * 126,
            y: 30 + (index / 4) * 122);
        _foldersById.Add(folder.Id, folder);
        SubscribeFolder(folder);
        CurrentFolder.Children.Add(folder);
        StatusMessage = $"Added {folder.Name}";
    }

    private void AddShortcut()
    {
        if (CurrentFolder is null)
        {
            return;
        }
        var definition = _shortcutCreationService.CreateShortcut();
        if (definition is null)
        {
            StatusMessage = "Shortcut creation canceled";
            return;
        }
        var index = CurrentFolder.Children.Count;
        var item = new DesktopItemViewModel(
            definition.Id,
            definition.Name,
            DesktopItemKind.Shortcut,
            "↗",
            BrushFrom(definition.Style.LabelColor),
            28 + (index % 4) * 126,
            30 + (index / 4) * 122,
            definition.TargetKind,
            definition.Target,
            definition.Arguments,
            definition.WorkingDirectory,
            definition.Style.IconPath,
            definition.Style.LabelColor);
        CurrentFolder.Children.Add(item);
        StatusMessage = $"Added {item.Name}";
    }

    private void CycleTheme()
    {
        CurrentFolder?.CyclePalette();
        StatusMessage = "Folder style changed";
    }

    private void SubscribeFolder(FolderViewModel folder)
    {
        folder.PropertyChanged += ItemPropertyChanged;
        folder.Children.CollectionChanged += ChildrenChanged;
        foreach (var child in folder.Children)
        {
            child.PropertyChanged += ItemPropertyChanged;
        }
    }

    private void ChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (DesktopItemViewModel item in e.NewItems)
            {
                item.PropertyChanged += ItemPropertyChanged;
            }
        }
        if (e.OldItems is not null)
        {
            foreach (DesktopItemViewModel item in e.OldItems)
            {
                item.PropertyChanged -= ItemPropertyChanged;
            }
        }
        LibraryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ItemPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        LibraryChanged?.Invoke(this, EventArgs.Empty);

    private void TrimBreadcrumbsAfter(int index)
    {
        while (Breadcrumbs.Count > index + 1)
        {
            Breadcrumbs.RemoveAt(Breadcrumbs.Count - 1);
        }
    }

    private static Brush BrushFrom(string color)
    {
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            return Brushes.DeepSkyBlue;
        }
    }
}
