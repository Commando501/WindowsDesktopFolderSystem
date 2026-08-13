using System.Diagnostics;
using DesktopFolders.App.ViewModels;

namespace DesktopFolders.App.Services;

public sealed record LaunchResult(bool Succeeded, string Message);

public sealed class ShortcutLauncher
{
    public LaunchResult Launch(DesktopItemViewModel item)
    {
        if (!ShortcutLaunchPolicy.TryCreateStartInfo(item, out var startInfo, out var error))
        {
            return new(false, error ?? "The shortcut could not be opened.");
        }

        try
        {
            Process.Start(startInfo!);
            return new(true, $"Opened {item.Name}");
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new(false, $"Could not open {item.Name}: {exception.Message}");
        }
    }
}
