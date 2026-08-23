using System.IO;
using System.Runtime.InteropServices;

namespace DesktopFolders.App.Services;

internal sealed record ResolvedWindowsShortcut(string TargetPath, string? Arguments, string? WorkingDirectory);

internal static class WindowsShortcutResolver
{
    public static bool TryResolve(string shortcutPath, out ResolvedWindowsShortcut? shortcut, out string? error)
    {
        shortcut = null;
        error = null;
        if (!Path.IsPathFullyQualified(shortcutPath) || !File.Exists(shortcutPath))
        {
            error = "The Windows shortcut is no longer available at its exact path.";
            return false;
        }

        object? shell = null;
        object? link = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("Windows shortcut resolution is unavailable.");
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("Windows shortcut resolution could not be created.");
            link = ((dynamic)shell).CreateShortcut(shortcutPath);
            var targetPath = ((string?)((dynamic)link).TargetPath)?.Trim();
            var arguments = ((string?)((dynamic)link).Arguments)?.Trim();
            var workingDirectory = ((string?)((dynamic)link).WorkingDirectory)?.Trim();

            if (string.IsNullOrWhiteSpace(targetPath)
                || !Path.IsPathFullyQualified(targetPath)
                || !File.Exists(targetPath))
            {
                error = "The Windows shortcut does not resolve to an existing application.";
                return false;
            }

            shortcut = new(targetPath, NullIfWhiteSpace(arguments), NullIfWhiteSpace(workingDirectory));
            return true;
        }
        catch (Exception)
        {
            error = "The Windows shortcut could not be resolved safely.";
            return false;
        }
        finally
        {
            ReleaseComObject(link);
            ReleaseComObject(shell);
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}
