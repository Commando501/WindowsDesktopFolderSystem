namespace DesktopFolders.Core.Domain;

public enum LibraryValidationCode
{
    InvalidValue,
    DuplicateId,
    MissingReference,
    DuplicatePlacement,
    FolderCycle
}

public sealed record LibraryValidationIssue(
    LibraryValidationCode Code,
    string Message,
    Guid? EntityId = null);

public sealed record LibraryValidationResult(IReadOnlyList<LibraryValidationIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

public static class LibraryValidator
{
    public static LibraryValidationResult Validate(DesktopLibrary? library)
    {
        var issues = new List<LibraryValidationIssue>();

        if (library is null)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                "The library document is required."));
            return new(issues);
        }

        if (library.SchemaVersion != LibrarySchema.CurrentVersion)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Schema version {library.SchemaVersion} is not supported; expected {LibrarySchema.CurrentVersion}."));
        }

        var folders = library.Folders ?? [];
        var shortcuts = library.Shortcuts ?? [];

        if (library.Folders is null || folders.Any(folder => folder is null))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                "The folder collection must not be null or contain null entries."));
        }

        if (library.Shortcuts is null || shortcuts.Any(shortcut => shortcut is null))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                "The shortcut collection must not be null or contain null entries."));
        }

        ValidateIds(folders, shortcuts, issues);

        var folderById = folders
            .Where(folder => folder is not null)
            .GroupBy(folder => folder.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var shortcutById = shortcuts
            .Where(shortcut => shortcut is not null)
            .GroupBy(shortcut => shortcut.Id)
            .ToDictionary(group => group.Key, group => group.First());

        if (library.RootFolderId == Guid.Empty)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                "The root folder ID must not be empty."));
        }
        else if (!folderById.ContainsKey(library.RootFolderId))
        {
            issues.Add(new(
                LibraryValidationCode.MissingReference,
                $"Root folder '{library.RootFolderId}' does not exist.",
                library.RootFolderId));
        }

        foreach (var folder in folderById.Values)
        {
            ValidateFolder(folder, folderById, shortcutById, issues);
        }

        foreach (var shortcut in shortcutById.Values)
        {
            if (string.IsNullOrWhiteSpace(shortcut.Name))
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"Shortcut '{shortcut.Id}' must have a name.",
                    shortcut.Id));
            }

            if (string.IsNullOrWhiteSpace(shortcut.Target))
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"Shortcut '{shortcut.Id}' must have a target.",
                    shortcut.Id));
            }

            if (shortcut.Style is null)
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"Shortcut '{shortcut.Id}' must have a visual style.",
                    shortcut.Id));
            }
        }

        ValidateFolderCycles(folderById, issues);
        return new(issues);
    }

    private static void ValidateIds(
        IEnumerable<FolderDefinition> folders,
        IEnumerable<ShortcutDefinition> shortcuts,
        ICollection<LibraryValidationIssue> issues)
    {
        var entities = folders
            .Where(folder => folder is not null)
            .Select(folder => (folder.Id, Kind: "folder"))
            .Concat(shortcuts
                .Where(shortcut => shortcut is not null)
                .Select(shortcut => (shortcut.Id, Kind: "shortcut")))
            .ToList();

        foreach (var entity in entities.Where(entity => entity.Id == Guid.Empty))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"A {entity.Kind} has an empty ID."));
        }

        foreach (var duplicate in entities.GroupBy(entity => entity.Id).Where(group => group.Count() > 1))
        {
            var kinds = string.Join(", ", duplicate.Select(entity => entity.Kind));
            issues.Add(new(
                LibraryValidationCode.DuplicateId,
                $"ID '{duplicate.Key}' is used by more than one entity ({kinds}).",
                duplicate.Key));
        }
    }

    private static void ValidateFolder(
        FolderDefinition folder,
        IReadOnlyDictionary<Guid, FolderDefinition> folderById,
        IReadOnlyDictionary<Guid, ShortcutDefinition> shortcutById,
        ICollection<LibraryValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(folder.Name))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a name.",
                folder.Id));
        }

        if (folder.Layout is null)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a layout.",
                folder.Id));
            return;
        }

        if (folder.Layout.Columns <= 0)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have at least one grid column.",
                folder.Id));
        }

        if (!double.IsFinite(folder.Layout.IconSize) || folder.Layout.IconSize <= 0)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a positive, finite icon size.",
                folder.Id));
        }

        if (folder.Style is null)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a visual style.",
                folder.Id));
        }
        else if (!double.IsFinite(folder.Style.BackgroundOpacity)
            || folder.Style.BackgroundOpacity is < 0 or > 1)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' background opacity must be between 0 and 1.",
                folder.Id));
        }

        var placements = folder.Layout.Items ?? [];
        if (folder.Layout.Items is null || placements.Any(placement => placement is null))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' item collection must not be null or contain null entries.",
                folder.Id));
        }

        var nonNullPlacements = placements.Where(placement => placement is not null).ToList();
        foreach (var duplicate in nonNullPlacements
            .GroupBy(item => (item.Kind, item.TargetId))
            .Where(group => group.Count() > 1))
        {
            issues.Add(new(
                LibraryValidationCode.DuplicatePlacement,
                $"Folder '{folder.Id}' contains {duplicate.Key.Kind} '{duplicate.Key.TargetId}' more than once.",
                folder.Id));
        }

        foreach (var placement in nonNullPlacements)
        {
            var targetExists = placement.Kind switch
            {
                LibraryItemKind.Folder => folderById.ContainsKey(placement.TargetId),
                LibraryItemKind.Shortcut => shortcutById.ContainsKey(placement.TargetId),
                _ => false
            };

            if (!targetExists)
            {
                issues.Add(new(
                    LibraryValidationCode.MissingReference,
                    $"Folder '{folder.Id}' references missing {placement.Kind} '{placement.TargetId}'.",
                    folder.Id));
            }

            if (placement.Order < 0)
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"An item in folder '{folder.Id}' has a negative order.",
                    folder.Id));
            }

            if (!double.IsFinite(placement.X) || !double.IsFinite(placement.Y))
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"An item in folder '{folder.Id}' has non-finite coordinates.",
                    folder.Id));
            }
        }
    }

    private static void ValidateFolderCycles(
        IReadOnlyDictionary<Guid, FolderDefinition> folderById,
        ICollection<LibraryValidationIssue> issues)
    {
        var states = new Dictionary<Guid, VisitState>();
        var path = new List<Guid>();
        var reportedEdges = new HashSet<(Guid From, Guid To)>();

        foreach (var folderId in folderById.Keys)
        {
            Visit(folderId);
        }

        void Visit(Guid folderId)
        {
            if (states.GetValueOrDefault(folderId) == VisitState.Complete)
            {
                return;
            }

            states[folderId] = VisitState.Visiting;
            path.Add(folderId);

            var children = folderById[folderId].Layout?.Items?
                .Where(item => item is not null
                    && item.Kind == LibraryItemKind.Folder
                    && folderById.ContainsKey(item.TargetId))
                .Select(item => item.TargetId)
                ?? [];

            foreach (var childId in children)
            {
                var childState = states.GetValueOrDefault(childId);
                if (childState == VisitState.NotVisited)
                {
                    Visit(childId);
                }
                else if (childState == VisitState.Visiting && reportedEdges.Add((folderId, childId)))
                {
                    var cycleStart = path.IndexOf(childId);
                    var cycle = path.Skip(cycleStart).Append(childId);
                    issues.Add(new(
                        LibraryValidationCode.FolderCycle,
                        $"Folder nesting contains a cycle: {string.Join(" -> ", cycle)}.",
                        childId));
                }
            }

            path.RemoveAt(path.Count - 1);
            states[folderId] = VisitState.Complete;
        }
    }

    private enum VisitState
    {
        NotVisited,
        Visiting,
        Complete
    }
}
