using System.Diagnostics;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public static class ShortcutLaunchPolicy
{
    public static bool TryCreateStartInfo(
        DesktopItemViewModel item,
        out ProcessStartInfo? startInfo,
        out string? error)
    {
        startInfo = null;
        error = null;

        if (item.Kind != DesktopItemKind.Shortcut || string.IsNullOrWhiteSpace(item.Target))
        {
            error = "The shortcut has no launch target.";
            return false;
        }

        if (!ShortcutTargetPolicy.TryValidate(
                item.TargetKind,
                item.Target,
                item.Arguments,
                item.WorkingDirectory,
                out error))
        {
            return false;
        }

        startInfo = new()
        {
            FileName = item.Target,
            Arguments = item.Arguments ?? string.Empty,
            WorkingDirectory = item.WorkingDirectory ?? string.Empty,
            UseShellExecute = true,
            Verb = string.Empty
        };
        return true;
    }
}
