namespace DesktopFolders.Core.Domain;

public enum LibraryValidationCode
{
    InvalidValue,
    LimitExceeded,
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
    public static LibraryValidationResult Validate(DesktopLibrary? library) =>
        ValidateCore(library, managedAssetRoot: null);

    public static LibraryValidationResult Validate(DesktopLibrary? library, string managedAssetRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(managedAssetRoot);
        return ValidateCore(library, Path.GetFullPath(managedAssetRoot));
    }

    private static LibraryValidationResult ValidateCore(DesktopLibrary? library, string? managedAssetRoot)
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

        AddCountIssue(folders.Count, LibraryLimits.MaxFolders, "folder", issues);
        AddCountIssue(shortcuts.Count, LibraryLimits.MaxShortcuts, "shortcut", issues);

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

        var boundedFolders = folders.Take(LibraryLimits.MaxFolders + 1).ToList();
        var boundedShortcuts = shortcuts.Take(LibraryLimits.MaxShortcuts + 1).ToList();
        ValidateIds(boundedFolders, boundedShortcuts, issues);

        var folderById = boundedFolders
            .Where(folder => folder is not null)
            .GroupBy(folder => folder.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var shortcutById = boundedShortcuts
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
            ValidateFolder(folder, folderById, shortcutById, managedAssetRoot, issues);
        }

        foreach (var shortcut in shortcutById.Values)
        {
            ValidateRequiredString(shortcut.Name, LibraryLimits.MaxNameLength, "name", "Shortcut", shortcut.Id, issues);
            ValidateRequiredString(shortcut.Target, LibraryLimits.MaxTargetLength, "target", "Shortcut", shortcut.Id, issues);
            ValidateOptionalString(shortcut.Arguments, LibraryLimits.MaxArgumentsLength, "arguments", "Shortcut", shortcut.Id, issues);
            ValidateOptionalString(
                shortcut.WorkingDirectory,
                LibraryLimits.MaxWorkingDirectoryLength,
                "working directory",
                "Shortcut",
                shortcut.Id,
                issues);
            ValidateShortcutTarget(shortcut, issues);

            if (shortcut.Style is null)
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"Shortcut '{shortcut.Id}' must have a visual style.",
                    shortcut.Id));
            }
            else
            {
                ValidateColor(shortcut.Style.LabelColor, "label", "Shortcut", shortcut.Id, issues);
                ValidateAssetPath(
                    shortcut.Style.IconPath,
                    managedAssetRoot,
                    "icon",
                    "Shortcut",
                    shortcut.Id,
                    issues);
            }
        }

        var totalPlacements = folderById.Values.Sum(
            folder => Math.Min((long)(folder.Layout?.Items?.Count ?? 0), LibraryLimits.MaxTotalPlacements + 1L));
        if (totalPlacements > LibraryLimits.MaxTotalPlacements)
        {
            issues.Add(new(
                LibraryValidationCode.LimitExceeded,
                $"The library has more than {LibraryLimits.MaxTotalPlacements} item placements."));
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
        string? managedAssetRoot,
        ICollection<LibraryValidationIssue> issues)
    {
        ValidateRequiredString(folder.Name, LibraryLimits.MaxNameLength, "name", "Folder", folder.Id, issues);

        if (folder.Layout is null)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a layout.",
                folder.Id));
            return;
        }

        if (folder.Layout.Columns is <= 0 or > LibraryLimits.MaxColumns)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' grid columns must be between 1 and {LibraryLimits.MaxColumns}.",
                folder.Id));
        }

        if (!double.IsFinite(folder.Layout.IconSize)
            || folder.Layout.IconSize is < LibraryLimits.MinIconSize or > LibraryLimits.MaxIconSize)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' icon size is outside the supported range.",
                folder.Id));
        }

        if (folder.Style is null)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' must have a visual style.",
                folder.Id));
        }
        else
        {
            if (!double.IsFinite(folder.Style.BackgroundOpacity)
                || folder.Style.BackgroundOpacity is < 0 or > 1)
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"Folder '{folder.Id}' background opacity must be between 0 and 1.",
                    folder.Id));
            }

            ValidateColor(folder.Style.LabelColor, "label", "Folder", folder.Id, issues);
            ValidateColor(folder.Style.BackgroundColor, "background", "Folder", folder.Id, issues);
            ValidateAssetPath(
                folder.Style.ClosedIconAssetPath,
                managedAssetRoot,
                "closed icon",
                "Folder",
                folder.Id,
                issues);
            ValidateAssetPath(
                folder.Style.BackgroundImageAssetPath,
                managedAssetRoot,
                "background image",
                "Folder",
                folder.Id,
                issues);
        }

        var placements = folder.Layout.Items ?? [];
        AddCountIssue(
            placements.Count,
            LibraryLimits.MaxPlacementsPerFolder,
            $"item placement in folder '{folder.Id}'",
            issues,
            folder.Id);
        if (folder.Layout.Items is null || placements.Any(placement => placement is null))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Folder '{folder.Id}' item collection must not be null or contain null entries.",
                folder.Id));
        }

        var nonNullPlacements = placements
            .Take(LibraryLimits.MaxPlacementsPerFolder + 1)
            .Where(placement => placement is not null)
            .ToList();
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

            if (!IsBoundedCoordinate(placement.X) || !IsBoundedCoordinate(placement.Y))
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"An item in folder '{folder.Id}' has coordinates outside the supported range.",
                    folder.Id));
            }
        }
    }

    private static void AddCountIssue(
        int count,
        int maximum,
        string entityName,
        ICollection<LibraryValidationIssue> issues,
        Guid? entityId = null)
    {
        if (count > maximum)
        {
            issues.Add(new(
                LibraryValidationCode.LimitExceeded,
                $"The library has more than {maximum} {entityName}s.",
                entityId));
        }
    }

    private static void ValidateRequiredString(
        string? value,
        int maximumLength,
        string fieldName,
        string entityKind,
        Guid entityId,
        ICollection<LibraryValidationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"{entityKind} '{entityId}' must have a {fieldName}.",
                entityId));
            return;
        }

        ValidateStringLength(value, maximumLength, fieldName, entityKind, entityId, issues);
    }

    private static void ValidateOptionalString(
        string? value,
        int maximumLength,
        string fieldName,
        string entityKind,
        Guid entityId,
        ICollection<LibraryValidationIssue> issues)
    {
        if (value is not null)
        {
            ValidateStringLength(value, maximumLength, fieldName, entityKind, entityId, issues);
        }
    }

    private static void ValidateStringLength(
        string value,
        int maximumLength,
        string fieldName,
        string entityKind,
        Guid entityId,
        ICollection<LibraryValidationIssue> issues)
    {
        if (value.Length > maximumLength)
        {
            issues.Add(new(
                LibraryValidationCode.LimitExceeded,
                $"{entityKind} '{entityId}' {fieldName} exceeds {maximumLength} characters.",
                entityId));
        }
    }

    private static bool IsBoundedCoordinate(double value) =>
        double.IsFinite(value) && Math.Abs(value) <= LibraryLimits.MaxCoordinateMagnitude;

    private static void ValidateColor(
        string? value,
        string fieldName,
        string entityKind,
        Guid entityId,
        ICollection<LibraryValidationIssue> issues)
    {
        var isValid = value is { Length: 7 or 9 }
            && value[0] == '#'
            && value.AsSpan(1).ToString().All(Uri.IsHexDigit);
        if (!isValid)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"{entityKind} '{entityId}' {fieldName} color must use #RRGGBB or #AARRGGBB.",
                entityId));
        }
    }

    private static void ValidateAssetPath(
        string? value,
        string? managedAssetRoot,
        string fieldName,
        string entityKind,
        Guid entityId,
        ICollection<LibraryValidationIssue> issues)
    {
        if (value is null)
        {
            return;
        }

        ValidateOptionalString(
            value,
            LibraryLimits.MaxAssetPathLength,
            $"{fieldName} asset path",
            entityKind,
            entityId,
            issues);
        if (value.Length > LibraryLimits.MaxAssetPathLength || managedAssetRoot is null)
        {
            return;
        }

        try
        {
            var candidatePath = Path.GetFullPath(value, managedAssetRoot);
            var rootWithSeparator = Path.TrimEndingDirectorySeparator(managedAssetRoot)
                + Path.DirectorySeparatorChar;
            if (!candidatePath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new(
                    LibraryValidationCode.InvalidValue,
                    $"{entityKind} '{entityId}' {fieldName} asset path is outside the managed asset root.",
                    entityId));
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"{entityKind} '{entityId}' {fieldName} asset path is invalid.",
                entityId));
        }
    }

    private static void ValidateShortcutTarget(
        ShortcutDefinition shortcut,
        ICollection<LibraryValidationIssue> issues)
    {
        if (!ShortcutTargetPolicy.TryValidate(
                shortcut.TargetKind,
                shortcut.Target,
                shortcut.Arguments,
                shortcut.WorkingDirectory,
                out var error))
        {
            issues.Add(new(
                LibraryValidationCode.InvalidValue,
                $"Shortcut '{shortcut.Id}' is invalid: {error}",
                shortcut.Id));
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
                .Take(LibraryLimits.MaxPlacementsPerFolder + 1)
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
