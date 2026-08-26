using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Services;

public static class ShortcutImportLimits
{
    public const int MaxInputs = 256;
}

public enum ShortcutImportInputKind
{
    FileSystemPath,
    Website
}

public sealed record ShortcutImportInput(
    ShortcutImportInputKind Kind,
    string Value);

public sealed record ShortcutImportRejection(
    string Input,
    string Reason);

public sealed record ShortcutImportBatch(
    IReadOnlyList<ShortcutDefinition> Accepted,
    IReadOnlyList<ShortcutImportRejection> Rejected);

public sealed record ShortcutImportSummary(
    int AddedCount,
    IReadOnlyList<ShortcutImportRejection> Rejections);
