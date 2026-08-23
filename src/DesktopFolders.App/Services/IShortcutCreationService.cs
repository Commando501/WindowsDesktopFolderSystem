using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public interface IShortcutCreationService
{
    ShortcutDefinition? CreateShortcut();
}
