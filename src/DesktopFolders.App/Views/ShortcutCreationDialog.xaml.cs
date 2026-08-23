using System.IO;
using System.Windows;
using System.Windows.Controls;
using DesktopFolders.Core.Domain;
using Microsoft.Win32;

namespace DesktopFolders.App.Views;

public partial class ShortcutCreationDialog : Window
{
    public ShortcutCreationDialog()
    {
        InitializeComponent();
    }

    public ShortcutDefinition? Shortcut { get; private set; }

    private ShortcutTargetKind SelectedKind =>
        Enum.Parse<ShortcutTargetKind>(((ComboBoxItem)KindBox.SelectedItem).Tag.ToString()!);

    private void KindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TargetBox is null)
        {
            return;
        }
        var website = SelectedKind == ShortcutTargetKind.Website;
        TargetBox.IsReadOnly = !website;
        BrowseButton.IsEnabled = !website;
        var application = SelectedKind == ShortcutTargetKind.Application;
        ArgumentsBox.IsEnabled = application;
        WorkingDirectoryBox.IsEnabled = application;
        if (!ArgumentsBox.IsEnabled)
        {
            ArgumentsBox.Clear();
            WorkingDirectoryBox.Clear();
        }
        TargetBox.Clear();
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

    private void SetSelectedTarget(string target)
    {
        TargetBox.Text = target;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            NameBox.Text = SelectedKind == ShortcutTargetKind.Folder
                ? new DirectoryInfo(target).Name
                : Path.GetFileNameWithoutExtension(target);
        }
        if (SelectedKind == ShortcutTargetKind.Application)
        {
            WorkingDirectoryBox.Text = Path.GetDirectoryName(target) ?? string.Empty;
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var target = TargetBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(target))
        {
            ErrorText.Text = "Choose a target and enter a name.";
            return;
        }
        if (name.Length > LibraryLimits.MaxNameLength)
        {
            ErrorText.Text = $"Enter a name up to {LibraryLimits.MaxNameLength} characters.";
            return;
        }
        var arguments = NullIfWhiteSpace(ArgumentsBox.Text);
        var workingDirectory = NullIfWhiteSpace(WorkingDirectoryBox.Text);
        if (!ShortcutTargetPolicy.TryValidate(
                SelectedKind,
                target,
                arguments,
                workingDirectory,
                out var error))
        {
            ErrorText.Text = error;
            return;
        }

        Shortcut = new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            TargetKind = SelectedKind,
            Target = target,
            Arguments = arguments,
            WorkingDirectory = workingDirectory
        };
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private static string? NullIfWhiteSpace(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
