using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;

namespace DesktopFolders.App;

public partial class MainWindow : Window
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += PositionAsDesktopCompanion;
    }

    private void PositionAsDesktopCompanion(object sender, RoutedEventArgs e)
    {
        var position = DesktopCompanionPositioning.GetInitialPosition(new(ActualWidth, ActualHeight));
        Left = position.X;
        Top = position.Y;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void FreeformThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (DataContext is not MainWindowViewModel { IsEditMode: true, CurrentFolder.IsFreeformLayout: true } ||
            sender is not Thumb { DataContext: DesktopItemViewModel item })
        {
            return;
        }

        item.X = Math.Clamp(item.X + e.HorizontalChange, 0, 500);
        item.Y = Math.Clamp(item.Y + e.VerticalChange, 0, 310);
    }

    private void FolderDropSurface_PreviewDragEnter(object sender, DragEventArgs e) =>
        UpdateShortcutDropFeedback(e);

    private void FolderDropSurface_PreviewDragOver(object sender, DragEventArgs e) =>
        UpdateShortcutDropFeedback(e);

    private void FolderDropSurface_PreviewDragLeave(object sender, DragEventArgs e)
    {
        SetShortcutDropActive(isActive: false);
        e.Handled = true;
    }

    private void FolderDropSurface_PreviewDrop(object sender, DragEventArgs e)
    {
        SetShortcutDropActive(isActive: false);
        if (DataContext is not MainWindowViewModel viewModel
            || !ShortcutDropDataReader.TryRead(e.Data, out var inputs))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var summary = viewModel.ImportShortcuts(inputs);
        e.Effects = summary.AddedCount > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        if (summary.Rejections.Count > 0)
        {
            MessageBox.Show(
                this,
                ShortcutImportMessageFormatter.Format(summary),
                "Shortcut import",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void UpdateShortcutDropFeedback(DragEventArgs e)
    {
        var canImport = DataContext is MainWindowViewModel { CurrentFolder: not null }
                        && ShortcutDropDataReader.TryRead(e.Data, out _);
        e.Effects = canImport ? DragDropEffects.Copy : DragDropEffects.None;
        SetShortcutDropActive(canImport);
        e.Handled = true;
    }

    private void SetShortcutDropActive(bool isActive)
    {
        FolderDropSurface.Background = (Brush)FindResource(
            isActive ? "FolderDropActiveSurfaceBrush" : "FolderDropSurfaceBrush");
        FolderDropSurface.BorderBrush = (Brush)FindResource(
            isActive ? "FolderDropActiveBorderBrush" : "FolderDropBorderBrush");
        FolderDropSurface.BorderThickness = new Thickness(isActive ? 2 : 1);
    }
}
