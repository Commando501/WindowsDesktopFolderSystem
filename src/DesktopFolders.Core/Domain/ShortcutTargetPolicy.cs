namespace DesktopFolders.Core.Domain;

public static class ShortcutTargetPolicy
{
    private static readonly HashSet<string> ProhibitedApplicationNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe",
        "powershell.exe",
        "powershell_ise.exe",
        "pwsh.exe"
    };

    private static readonly HashSet<string> ProhibitedFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bat",
        ".cmd",
        ".com",
        ".exe",
        ".hta",
        ".js",
        ".jse",
        ".lnk",
        ".ps1",
        ".ps1xml",
        ".psd1",
        ".psm1",
        ".vbe",
        ".vbs",
        ".wsf",
        ".wsh"
    };

    public static bool TryValidate(
        ShortcutTargetKind kind,
        string? target,
        string? arguments,
        string? workingDirectory,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(target))
        {
            error = "The shortcut target is required.";
            return false;
        }

        if (target.Any(char.IsControl)
            || arguments?.Any(char.IsControl) == true
            || workingDirectory?.Any(char.IsControl) == true)
        {
            error = "Shortcut target fields must not contain control characters.";
            return false;
        }

        if (target.Length > LibraryLimits.MaxTargetLength
            || arguments?.Length > LibraryLimits.MaxArgumentsLength
            || workingDirectory?.Length > LibraryLimits.MaxWorkingDirectoryLength)
        {
            error = "Shortcut target fields exceed the library persistence limits.";
            return false;
        }

        switch (kind)
        {
            case ShortcutTargetKind.Command:
                error = "Command shortcuts are disabled in this release for safety.";
                return false;

            case ShortcutTargetKind.Website:
                if (!Uri.TryCreate(target, UriKind.Absolute, out var uri)
                    || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    error = "Website shortcuts must use an HTTP or HTTPS address.";
                    return false;
                }
                if (arguments is not null || workingDirectory is not null)
                {
                    error = "Website shortcuts cannot have arguments or a working directory.";
                    return false;
                }
                return true;

            case ShortcutTargetKind.Application:
                var extension = Path.GetExtension(target);
                if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                    && !extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    error = "Application shortcuts must target an .exe or Windows .lnk file.";
                    return false;
                }
                if (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                    && ProhibitedApplicationNames.Contains(Path.GetFileName(target)))
                {
                    error = "Shortcuts cannot launch cmd.exe or PowerShell.";
                    return false;
                }
                return true;

            case ShortcutTargetKind.File:
                if (ProhibitedFileExtensions.Contains(Path.GetExtension(target)))
                {
                    error = "Executable, command, script, and .lnk targets must not be added as file shortcuts.";
                    return false;
                }
                if (arguments is not null || workingDirectory is not null)
                {
                    error = "File shortcuts cannot have arguments or a working directory.";
                    return false;
                }
                return true;

            case ShortcutTargetKind.Folder:
                if (arguments is not null || workingDirectory is not null)
                {
                    error = "Folder shortcuts cannot have arguments or a working directory.";
                    return false;
                }
                return true;

            default:
                error = "The shortcut target kind is not supported.";
                return false;
        }
    }
}
