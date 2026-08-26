using System.IO;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public sealed class ShortcutImportService : IShortcutImportService
{
    public ShortcutImportBatch Import(IReadOnlyList<ShortcutImportInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var accepted = new List<ShortcutDefinition>();
        var rejected = new List<ShortcutImportRejection>();
        var count = Math.Min(inputs.Count, ShortcutImportLimits.MaxInputs);

        for (var index = 0; index < count; index++)
        {
            var input = inputs[index];
            if (input is null)
            {
                rejected.Add(new(string.Empty, "The dropped shortcut input is missing."));
                continue;
            }

            if (TryCreateDefinition(input, out var definition, out var reason))
            {
                accepted.Add(definition!);
            }
            else
            {
                rejected.Add(new(input.Value ?? string.Empty, reason!));
            }
        }

        if (inputs.Count > ShortcutImportLimits.MaxInputs)
        {
            rejected.Add(new(
                string.Empty,
                $"Only the first {ShortcutImportLimits.MaxInputs} dropped items were considered."));
        }

        return new(accepted, rejected);
    }

    private static bool TryCreateDefinition(
        ShortcutImportInput input,
        out ShortcutDefinition? definition,
        out string? reason)
    {
        definition = null;
        reason = null;
        if (string.IsNullOrWhiteSpace(input.Value) || input.Value.Any(char.IsControl))
        {
            reason = "The dropped shortcut target is invalid.";
            return false;
        }

        return input.Kind switch
        {
            ShortcutImportInputKind.FileSystemPath =>
                TryCreateFileSystemDefinition(input.Value, out definition, out reason),
            ShortcutImportInputKind.Website =>
                TryCreateWebsiteDefinition(input.Value, out definition, out reason),
            _ => RejectUnsupported(out definition, out reason)
        };
    }

    private static bool TryCreateFileSystemDefinition(
        string value,
        out ShortcutDefinition? definition,
        out string? reason)
    {
        definition = null;
        reason = null;
        if (!Path.IsPathFullyQualified(value))
        {
            reason = "Dropped files and folders must use a fully qualified path.";
            return false;
        }

        string path;
        try
        {
            path = Path.GetFullPath(value);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            reason = "The dropped filesystem path is invalid.";
            return false;
        }

        ShortcutTargetKind kind;
        string name;
        string? workingDirectory = null;
        if (Directory.Exists(path))
        {
            kind = ShortcutTargetKind.Folder;
            name = new DirectoryInfo(path).Name;
        }
        else if (File.Exists(path))
        {
            var extension = Path.GetExtension(path);
            kind = extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                   || extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                ? ShortcutTargetKind.Application
                : ShortcutTargetKind.File;
            name = Path.GetFileNameWithoutExtension(path);
            if (kind == ShortcutTargetKind.Application
                && extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                workingDirectory = Path.GetDirectoryName(path);
            }
        }
        else
        {
            reason = "The dropped file or folder no longer exists.";
            return false;
        }

        return TryCreateDefinition(name, kind, path, workingDirectory, out definition, out reason);
    }

    private static bool TryCreateWebsiteDefinition(
        string value,
        out ShortcutDefinition? definition,
        out string? reason)
    {
        definition = null;
        reason = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            reason = "Dropped websites must use an HTTP or HTTPS address.";
            return false;
        }

        return TryCreateDefinition(
            uri.IdnHost,
            ShortcutTargetKind.Website,
            uri.AbsoluteUri,
            workingDirectory: null,
            out definition,
            out reason);
    }

    private static bool TryCreateDefinition(
        string name,
        ShortcutTargetKind kind,
        string target,
        string? workingDirectory,
        out ShortcutDefinition? definition,
        out string? reason)
    {
        definition = null;
        reason = null;
        if (string.IsNullOrWhiteSpace(name) || name.Length > LibraryLimits.MaxNameLength)
        {
            reason = "The dropped target does not have a supported shortcut name.";
            return false;
        }
        if (!ShortcutTargetPolicy.TryValidate(
                kind,
                target,
                arguments: null,
                workingDirectory,
                out reason))
        {
            return false;
        }

        definition = new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            TargetKind = kind,
            Target = target,
            WorkingDirectory = workingDirectory
        };
        return true;
    }

    private static bool RejectUnsupported(
        out ShortcutDefinition? definition,
        out string? reason)
    {
        definition = null;
        reason = "The dropped shortcut input type is not supported.";
        return false;
    }
}
