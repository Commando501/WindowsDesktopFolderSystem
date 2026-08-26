using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

internal sealed class ShortcutImportCapacityPolicy(
    int maxShortcuts,
    int maxPlacementsPerFolder,
    long maxTotalPlacements)
{
    public static ShortcutImportCapacityPolicy Default { get; } = new(
        LibraryLimits.MaxShortcuts,
        LibraryLimits.MaxPlacementsPerFolder,
        LibraryLimits.MaxTotalPlacements);

    public bool TryAllow(
        int shortcutCount,
        int currentFolderPlacementCount,
        long totalPlacementCount,
        out string reason)
    {
        if (shortcutCount >= maxShortcuts)
        {
            reason = "The library has reached its shortcut limit.";
            return false;
        }
        if (currentFolderPlacementCount >= maxPlacementsPerFolder)
        {
            reason = "The open folder has reached its item limit.";
            return false;
        }
        if (totalPlacementCount >= maxTotalPlacements)
        {
            reason = "The library has reached its total item-placement limit.";
            return false;
        }

        reason = string.Empty;
        return true;
    }
}
