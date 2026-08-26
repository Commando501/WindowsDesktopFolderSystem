using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DesktopFolders.App.Services;
using DesktopFolders.App.Views;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private readonly Guid _rootFolderId;
    private readonly Dictionary<Guid, FolderViewModel> _foldersById;
    private readonly Dictionary<Guid, ShortcutDefinition> _shortcutsById;
    private readonly ShortcutLauncher _shortcutLauncher;
    private readonly IShortcutCreationService _shortcutCreationService;
    private readonly IShortcutImportService _shortcutImportService;
    private readonly ShortcutImportCapacityPolicy _shortcutImportCapacityPolicy;
    private FolderViewModel? _currentFolder;
    private bool _isEditMode;
    private int _libraryChangeBatchDepth;
    private bool _libraryChangePending;
    private int _folderSequence = 1;
    private string _statusMessage;
    private string _updateStatusMessage;

    public MainWindowViewModel(
        LibraryViewModelGraph graph,
        ShortcutLauncher shortcutLauncher,
        IShortcutCreationService shortcutCreationService,
        IShortcutImportService shortcutImportService,
        string initialStatus = "Ready",
        string initialUpdateStatus = "Checking for updates…")
    {
        ArgumentNullException.ThrowIfNull(graph);
        _rootFolderId = graph.RootFolderId;
        _foldersById = graph.FoldersById.ToDictionary(pair => pair.Key, pair => pair.Value);
        _shortcutsById = graph.ShortcutsById.ToDictionary(pair => pair.Key, pair => pair.Value);
        _shortcutLauncher = shortcutLauncher;
        _shortcutCreationService = shortcutCreationService;
        _shortcutImportService = shortcutImportService;
        _shortcutImportCapacityPolicy = ShortcutImportCapacityPolicy.Default;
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
        AddFolderCommand = new RelayCommand(() => AddFolder(CurrentFolder ?? _foldersById[_rootFolderId]));
        AddTopLevelFolderCommand = new RelayCommand(() => AddFolder(_foldersById[_rootFolderId]));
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
    public ICommand AddTopLevelFolderCommand { get; }
    public ICommand AddShortcutCommand { get; }
    public ICommand CycleThemeCommand { get; }

    public DesktopLibrary CreateSnapshot() =>
        LibraryViewModelMapper.ToLibrary(_rootFolderId, _foldersById.Values, _shortcutsById.Values);

    public ShortcutImportSummary ImportShortcuts(IReadOnlyList<ShortcutImportInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (CurrentFolder is null)
        {
            const string reason = "Open a folder before dropping shortcuts.";
            StatusMessage = reason;
            return new(0, [new(string.Empty, reason)]);
        }

        var batch = _shortcutImportService.Import(inputs);
        var rejections = batch.Rejected.ToList();
        var currentFolder = CurrentFolder;
        var placedTargets = currentFolder.Children
            .Where(item => item.Kind == DesktopItemKind.Shortcut)
            .Select(item => (item.TargetKind, Target: item.Target ?? string.Empty))
            .ToList();
        var shortcutCount = _shortcutsById.Count;
        var currentFolderPlacementCount = currentFolder.Children.Count;
        long totalPlacementCount = _foldersById.Values.Sum(folder => (long)folder.Children.Count);
        var addedCount = 0;

        BeginLibraryChangeBatch();
        try
        {
            foreach (var definition in batch.Accepted)
            {
                if (!TryValidateImportedDefinition(definition, out var invalidReason))
                {
                    rejections.Add(new(definition.Target, invalidReason));
                    continue;
                }
                if (_shortcutsById.ContainsKey(definition.Id))
                {
                    rejections.Add(new(definition.Target, "A shortcut with this identity already exists."));
                    continue;
                }
                if (placedTargets.Any(placed => TargetsMatch(
                        definition.TargetKind,
                        definition.Target,
                        placed.TargetKind,
                        placed.Target)))
                {
                    rejections.Add(new(definition.Target, "This target already has a shortcut in the open folder."));
                    continue;
                }
                if (!_shortcutImportCapacityPolicy.TryAllow(
                        shortcutCount,
                        currentFolderPlacementCount,
                        totalPlacementCount,
                        out var capacityReason))
                {
                    rejections.Add(new(definition.Target, capacityReason));
                    continue;
                }

                var item = CreateShortcutItem(definition, currentFolderPlacementCount);
                _shortcutsById.Add(definition.Id, definition);
                currentFolder.Children.Add(item);
                placedTargets.Add((definition.TargetKind, definition.Target));
                shortcutCount++;
                currentFolderPlacementCount++;
                totalPlacementCount++;
                addedCount++;
            }
        }
        finally
        {
            EndLibraryChangeBatch();
        }

        StatusMessage = rejections.Count == 0
            ? $"Added {addedCount} {(addedCount == 1 ? "shortcut" : "shortcuts")}"
            : $"Added {addedCount} {(addedCount == 1 ? "shortcut" : "shortcuts")}; "
              + $"skipped {rejections.Count} {(rejections.Count == 1 ? "item" : "items")}";
        return new(addedCount, rejections);
    }

    public bool TryRenameItem(DesktopItemViewModel item, string name)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!TryNormalizeName(name, out var normalizedName))
        {
            return false;
        }

        if (item.Kind == DesktopItemKind.Shortcut)
        {
            var definition = DefinitionFrom(item) with { Name = normalizedName };
            ApplyShortcutDefinition(definition);
        }
        else
        {
            item.Rename(normalizedName);
        }

        StatusMessage = $"Renamed to {normalizedName}";
        return true;
    }

    public bool TryEditShortcut(DesktopItemViewModel item, ShortcutDefinition replacement)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(replacement);
        if (item.Kind != DesktopItemKind.Shortcut)
        {
            StatusMessage = "Only shortcuts can use shortcut settings.";
            return false;
        }
        if (!TryNormalizeName(replacement.Name, out var normalizedName))
        {
            return false;
        }
        if (!ShortcutTargetPolicy.TryValidate(
                replacement.TargetKind,
                replacement.Target,
                replacement.Arguments,
                replacement.WorkingDirectory,
                out var error))
        {
            StatusMessage = error ?? "The shortcut settings are not safe.";
            return false;
        }

        var normalized = replacement with { Id = item.Id, Name = normalizedName };
        ApplyShortcutDefinition(normalized);
        StatusMessage = $"Updated {normalizedName}";
        return true;
    }

    public bool TryRemoveItem(DesktopItemViewModel item, Func<string, bool> confirm)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(confirm);

        var confirmation = item is FolderViewModel folder && folder.Children.Count > 0
            ? $"Remove '{item.Name}' and its nested folders from this library? Shortcuts inside will remain unplaced. Shortcut targets will never be moved or deleted."
            : $"Remove '{item.Name}' from this library? Its target will never be moved or deleted.";
        if (!confirm(confirmation))
        {
            StatusMessage = "Removal canceled";
            return false;
        }

        if (item is FolderViewModel folderToRemove)
        {
            RemoveFolderTree(folderToRemove);
        }
        else
        {
            _shortcutsById.Remove(item.Id);
            RemovePlacements(item.Id, DesktopItemKind.Shortcut);
        }

        StatusMessage = $"Removed {item.Name} from the library. Targets were left untouched.";
        return true;
    }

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
        if (IsEditMode && parameter is DesktopItemViewModel editableItem)
        {
            EditItem(editableItem);
            return;
        }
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

    private void EditItem(DesktopItemViewModel item)
    {
        var dialog = new LibraryItemEditingDialog(item)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        if (dialog.ShowDialog() != true)
        {
            StatusMessage = "Editing canceled";
            return;
        }
        if (dialog.RemoveRequested)
        {
            TryRemoveItem(
                item,
                message => MessageBox.Show(
                    System.Windows.Application.Current?.MainWindow,
                    message,
                    "Confirm library removal",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No) == MessageBoxResult.Yes);
            return;
        }
        if (item is FolderViewModel)
        {
            TryRenameItem(item, dialog.ItemName);
            return;
        }
        if (dialog.Shortcut is not null)
        {
            TryEditShortcut(item, dialog.Shortcut);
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

    private void AddFolder(FolderViewModel parent)
    {
        var index = parent.Children.Count;
        var folder = new FolderViewModel(
            Guid.NewGuid(),
            $"New folder {_folderSequence++}",
            "▦",
            FolderPalette.At(index + 1),
            x: 28 + (index % 4) * 126,
            y: 30 + (index / 4) * 122);
        _foldersById.Add(folder.Id, folder);
        SubscribeFolder(folder);
        parent.Children.Add(folder);
        if (parent.Id == _rootFolderId)
        {
            DesktopFolders.Add(folder);
        }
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
        var item = CreateShortcutItem(definition, CurrentFolder.Children.Count);
        CurrentFolder.Children.Add(item);
        _shortcutsById[definition.Id] = definition;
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

    private void UnsubscribeFolder(FolderViewModel folder)
    {
        folder.PropertyChanged -= ItemPropertyChanged;
        folder.Children.CollectionChanged -= ChildrenChanged;
        foreach (var child in folder.Children)
        {
            child.PropertyChanged -= ItemPropertyChanged;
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
        NotifyLibraryChanged();
    }

    private void ItemPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        NotifyLibraryChanged();

    private void BeginLibraryChangeBatch() => _libraryChangeBatchDepth++;

    private void EndLibraryChangeBatch()
    {
        if (_libraryChangeBatchDepth <= 0)
        {
            throw new InvalidOperationException("A library-change batch was ended without being started.");
        }

        _libraryChangeBatchDepth--;
        if (_libraryChangeBatchDepth == 0 && _libraryChangePending)
        {
            _libraryChangePending = false;
            LibraryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void NotifyLibraryChanged()
    {
        if (_libraryChangeBatchDepth > 0)
        {
            _libraryChangePending = true;
            return;
        }

        LibraryChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RemoveFolderTree(FolderViewModel folder)
    {
        var foldersToRemove = EnumerateFolderTree(folder).ToList();
        var folderIds = foldersToRemove.Select(item => item.Id).ToHashSet();

        foreach (var removedFolder in foldersToRemove)
        {
            UnsubscribeFolder(removedFolder);
            _foldersById.Remove(removedFolder.Id);
        }

        if (CurrentFolder is not null && folderIds.Contains(CurrentFolder.Id))
        {
            Breadcrumbs.Clear();
            CurrentFolder = null;
            BackCommand.RaiseCanExecuteChanged();
        }

        RemovePlacements(folder.Id, DesktopItemKind.Folder);
        foreach (var removedFolder in foldersToRemove)
        {
            DesktopFolders.Remove(removedFolder);
        }
    }

    private void RemovePlacements(Guid itemId, DesktopItemKind kind)
    {
        foreach (var parent in _foldersById.Values)
        {
            for (var index = parent.Children.Count - 1; index >= 0; index--)
            {
                var child = parent.Children[index];
                if (child.Id == itemId && child.Kind == kind)
                {
                    parent.Children.RemoveAt(index);
                }
            }
        }
    }

    private static IEnumerable<FolderViewModel> EnumerateFolderTree(FolderViewModel folder)
    {
        yield return folder;
        foreach (var child in folder.Children.OfType<FolderViewModel>())
        {
            foreach (var descendant in EnumerateFolderTree(child))
            {
                yield return descendant;
            }
        }
    }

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

    private static DesktopItemViewModel CreateShortcutItem(
        ShortcutDefinition definition,
        int placementIndex) => new(
            definition.Id,
            definition.Name,
            DesktopItemKind.Shortcut,
            "↗",
            BrushFrom(definition.Style.LabelColor),
            28 + (placementIndex % 4) * 126,
            30 + (placementIndex / 4) * 122,
            definition.TargetKind,
            definition.Target,
            definition.Arguments,
            definition.WorkingDirectory,
            definition.Style.IconPath,
            definition.Style.LabelColor);

    private static bool TryValidateImportedDefinition(
        ShortcutDefinition definition,
        out string reason)
    {
        if (definition.Id == Guid.Empty)
        {
            reason = "The imported shortcut identity is invalid.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(definition.Name)
            || definition.Name.Length > LibraryLimits.MaxNameLength)
        {
            reason = "The imported shortcut name is invalid.";
            return false;
        }
        if (!ShortcutTargetPolicy.TryValidate(
                definition.TargetKind,
                definition.Target,
                definition.Arguments,
                definition.WorkingDirectory,
                out var validationReason))
        {
            reason = validationReason ?? "The imported shortcut target is not safe.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private static bool TargetsMatch(
        ShortcutTargetKind leftKind,
        string leftTarget,
        ShortcutTargetKind rightKind,
        string rightTarget)
    {
        if (leftKind != rightKind)
        {
            return false;
        }

        if (leftKind == ShortcutTargetKind.Website)
        {
            return string.Equals(
                CanonicalWebsite(leftTarget),
                CanonicalWebsite(rightTarget),
                StringComparison.Ordinal);
        }

        return string.Equals(
            CanonicalWindowsPath(leftTarget),
            CanonicalWindowsPath(rightTarget),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string CanonicalWebsite(string target)
    {
        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri))
        {
            return target;
        }

        var builder = new UriBuilder(uri)
        {
            Scheme = uri.Scheme.ToLowerInvariant(),
            Host = uri.IdnHost.ToLowerInvariant(),
            Port = uri.IsDefaultPort ? -1 : uri.Port
        };
        return builder.Uri.AbsoluteUri;
    }

    private static string CanonicalWindowsPath(string target)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return target;
        }
    }

    private void ApplyShortcutDefinition(ShortcutDefinition definition)
    {
        _shortcutsById[definition.Id] = definition;
        foreach (var placement in _foldersById.Values
                     .SelectMany(folder => folder.Children)
                     .Where(item => item.Kind == DesktopItemKind.Shortcut && item.Id == definition.Id)
                     .Distinct())
        {
            placement.ApplyShortcutDefinition(definition);
        }
    }

    private ShortcutDefinition DefinitionFrom(DesktopItemViewModel item)
    {
        if (_shortcutsById.TryGetValue(item.Id, out var preserved))
        {
            return preserved with
            {
                Name = item.Name,
                TargetKind = item.TargetKind,
                Target = item.Target ?? string.Empty,
                Arguments = item.Arguments,
                WorkingDirectory = item.WorkingDirectory
            };
        }

        return new()
        {
            Id = item.Id,
            Name = item.Name,
            TargetKind = item.TargetKind,
            Target = item.Target ?? string.Empty,
            Arguments = item.Arguments,
            WorkingDirectory = item.WorkingDirectory,
            Style = new() { IconPath = item.IconPath, LabelColor = item.LabelColor }
        };
    }

    private bool TryNormalizeName(string? name, out string normalizedName)
    {
        normalizedName = name?.Trim() ?? string.Empty;
        if (normalizedName.Length == 0)
        {
            StatusMessage = "Enter a name.";
            return false;
        }
        if (normalizedName.Length > LibraryLimits.MaxNameLength)
        {
            StatusMessage = $"Names must be {LibraryLimits.MaxNameLength} characters or fewer.";
            return false;
        }
        return true;
    }
}
