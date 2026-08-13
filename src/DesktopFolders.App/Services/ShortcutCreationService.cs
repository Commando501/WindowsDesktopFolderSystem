using DesktopFolders.App.Views;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public sealed class ShortcutCreationService : IShortcutCreationService
{
    public ShortcutDefinition? CreateShortcut()
    {
        var dialog = new ShortcutCreationDialog
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.Shortcut : null;
    }
}
