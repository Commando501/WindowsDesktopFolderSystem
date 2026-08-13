using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
        var workArea = SystemParameters.WorkArea;
        Left = Math.Max(workArea.Left + 24, workArea.Right - ActualWidth - 36);
        Top = Math.Max(workArea.Top + 24, workArea.Top + 36);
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
}
