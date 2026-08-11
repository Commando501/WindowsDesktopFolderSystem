namespace DesktopFolders.Core.Domain;

public static class LibrarySchema
{
    public const int CurrentVersion = 1;
}

/// <summary>
/// The normalized, persisted state for a desktop-folder library.
/// </summary>
public sealed record DesktopLibrary
{
    public int SchemaVersion { get; init; } = LibrarySchema.CurrentVersion;

    /// <summary>
    /// A regular folder that acts as the desktop-level container. Its items are the
    /// folders and shortcuts shown at the top level.
    /// </summary>
    public Guid RootFolderId { get; init; }

    public List<FolderDefinition> Folders { get; init; } = [];

    public List<ShortcutDefinition> Shortcuts { get; init; } = [];
}
