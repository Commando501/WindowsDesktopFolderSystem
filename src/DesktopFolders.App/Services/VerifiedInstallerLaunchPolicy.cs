using System.Diagnostics;
using System.IO;
using DesktopFolders.Update;

namespace DesktopFolders.App.Services;

public static class VerifiedInstallerLaunchPolicy
{
    public static bool TryCreateStartInfo(
        VerifiedInstaller installer,
        out ProcessStartInfo? startInfo,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(installer);
        startInfo = null;
        error = null;

        if (!Path.IsPathFullyQualified(installer.InstallerPath)
            || !installer.InstallerPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(installer.InstallerPath))
        {
            error = "The verified installer is no longer available at its exact downloaded path.";
            return false;
        }

        startInfo = new()
        {
            FileName = installer.InstallerPath,
            Arguments = string.Empty,
            WorkingDirectory = Path.GetDirectoryName(installer.InstallerPath) ?? string.Empty,
            UseShellExecute = true,
            Verb = string.Empty
        };
        return true;
    }
}
