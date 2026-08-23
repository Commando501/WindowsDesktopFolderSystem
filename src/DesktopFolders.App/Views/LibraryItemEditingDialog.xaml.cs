using System.IO;
using System.Windows;
using System.Windows.Controls;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;
using Microsoft.Win32;

namespace DesktopFolders.App.Views;

public partial class LibraryItemEditingDialog : Window
{
    private readonly DesktopItemViewModel _item;

    public LibraryItemEditingDialog(DesktopItemViewModel item)
    {
        _item = item ?? throw new ArgumentNullException(nameof(item));
        InitializeComponent();
        NameBox.Text = item.Name;
        ShortcutFields.Visibility = item.Kind == DesktopItemKind.Shortcut ? Visibility.Visible : Visibility.Collapsed;
        if (item.Kind == DesktopItemKind.Shortcut)
        {
            SelectKind(item.TargetKind);
            TargetBox.Text = item.Target;
            ArgumentsBox.Text = item.Arguments;
            WorkingDirectoryBox.Text = item.WorkingDirectory;
        }
    }

    public bool RemoveRequested { get; private set; }

    public string ItemName { get; private set; } = string.Empty;

    public ShortcutDefinition? Shortcut { get; private set; }

    private ShortcutTargetKind SelectedKind =>
        Enum.Parse<ShortcutTargetKind>(((ComboBoxItem)KindBox.SelectedItem).Tag.ToString()!);

    private void KindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TargetBox is null || KindBox.SelectedItem is null)
        {
            return;
        }
        var website = SelectedKind == ShortcutTargetKind.Website;
        TargetBox.IsReadOnly = !website;
        BrowseButton.IsEnabled = !website;
        var application = SelectedKind == ShortcutTargetKind.Application;
        ArgumentsBox.IsEnabled = application;
        WorkingDirectoryBox.IsEnabled = application;
        if (!application)
        {
            ArgumentsBox.Clear();
            WorkingDirectoryBox.Clear();
        }
        ErrorText.Text = string.Empty;
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedKind == ShortcutTargetKind.Folder)
        {
            var folderDialog = new OpenFolderDialog { Title = "Choose shortcut folder" };
            if (folderDialog.ShowDialog(this) == true)
            {
                SetSelectedTarget(folderDialog.FolderName);
            }
            return;
        }

        var application = SelectedKind == ShortcutTargetKind.Application;
        var fileDialog = new OpenFileDialog
        {
            Title = application ? "Choose application or Windows shortcut" : "Choose file",
            Filter = application
                ? "Applications and shortcuts (*.exe;*.lnk)|*.exe;*.lnk"
                : "All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (fileDialog.ShowDialog(this) == true)
        {
            SetSelectedTarget(fileDialog.FileName);
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || name.Length > LibraryLimits.MaxNameLength)
        {
            ErrorText.Text = $"Enter a name up to {LibraryLimits.MaxNameLength} characters.";
            return;
        }

        ItemName = name;
        if (_item.Kind == DesktopItemKind.Shortcut)
        {
            var target = TargetBox.Text.Trim();
            var arguments = NullIfWhiteSpace(ArgumentsBox.Text);
            var workingDirectory = NullIfWhiteSpace(WorkingDirectoryBox.Text);
            if (!ShortcutTargetPolicy.TryValidate(SelectedKind, target, arguments, workingDirectory, out var error))
            {
                ErrorText.Text = error;
                return;
            }
            Shortcut = new()
            {
                Id = _item.Id,
                Name = name,
                TargetKind = SelectedKind,
                Target = target,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                Style = new() { IconPath = _item.IconPath, LabelColor = _item.LabelColor }
            };
        }
        DialogResult = true;
    }

    private void RemoveButton_Click(object sender, RoutedEventArgs e)
    {
        RemoveRequested = true;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SelectKind(ShortcutTargetKind kind)
    {
        foreach (ComboBoxItem item in KindBox.Items)
        {
            if (string.Equals(item.Tag?.ToString(), kind.ToString(), StringComparison.Ordinal))
            {
                KindBox.SelectedItem = item;
                return;
            }
        }
        KindBox.SelectedIndex = 0;
    }

    private void SetSelectedTarget(string target)
    {
        TargetBox.Text = target;
        if (SelectedKind == ShortcutTargetKind.Application)
        {
            WorkingDirectoryBox.Text = Path.GetDirectoryName(target) ?? string.Empty;
        }
    }

    private static string? NullIfWhiteSpace(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
