using System.Diagnostics;
using System.IO;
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

        if (item.TargetKind == ShortcutTargetKind.Application
            && Path.GetExtension(item.Target).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            if (!WindowsShortcutResolver.TryResolve(item.Target, out var resolvedShortcut, out error))
            {
                return false;
            }

            if (!Path.GetExtension(resolvedShortcut!.TargetPath).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                error = "Windows shortcuts must resolve directly to an application executable.";
                return false;
            }

            var arguments = item.Arguments ?? resolvedShortcut.Arguments;
            var workingDirectory = item.WorkingDirectory ?? resolvedShortcut.WorkingDirectory;
            if (!ShortcutTargetPolicy.TryValidate(
                    ShortcutTargetKind.Application,
                    resolvedShortcut.TargetPath,
                    arguments,
                    workingDirectory,
                    out error))
            {
                return false;
            }

            startInfo = new()
            {
                FileName = resolvedShortcut.TargetPath,
                Arguments = arguments ?? string.Empty,
                WorkingDirectory = workingDirectory ?? string.Empty,
                UseShellExecute = false,
                Verb = string.Empty
            };
            return true;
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
