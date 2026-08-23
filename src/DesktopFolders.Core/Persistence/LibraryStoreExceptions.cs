using DesktopFolders.Core.Domain;

namespace DesktopFolders.Core.Persistence;

public sealed class LibraryDocumentTooLargeException : IOException
{
    public LibraryDocumentTooLargeException()
        : base($"The library document exceeds the {LibraryLimits.MaxJsonBytes}-byte limit.")
    {
    }
}

public sealed class UnsupportedLibrarySchemaException : Exception
{
    public UnsupportedLibrarySchemaException(int actualVersion)
        : base($"Library schema version {actualVersion} is not supported; expected {LibrarySchema.CurrentVersion}.")
    {
        ActualVersion = actualVersion;
    }

    public int ActualVersion { get; }
}

public sealed class InvalidLibraryException : Exception
{
    public InvalidLibraryException(IReadOnlyList<LibraryValidationIssue> issues)
        : base($"The library is invalid: {string.Join("; ", issues.Select(issue => issue.Message))}")
    {
        Issues = issues;
    }

    public IReadOnlyList<LibraryValidationIssue> Issues { get; }
}

public sealed class LibraryLoadException : IOException
{
    public LibraryLoadException(string primaryPath, Exception primaryFailure, Exception backupFailure)
        : base(
            "Could not load the library or its backup. "
            + $"Primary failure: {primaryFailure.GetType().Name}. "
            + $"Backup failure: {backupFailure.GetType().Name}.",
            primaryFailure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryPath);
        PrimaryFailure = primaryFailure;
        BackupFailure = backupFailure;
    }

    public Exception PrimaryFailure { get; }

    public Exception BackupFailure { get; }
}
