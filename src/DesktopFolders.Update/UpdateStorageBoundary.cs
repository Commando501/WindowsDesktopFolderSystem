namespace DesktopFolders.Update;

internal sealed class UpdateStorageBoundary
{
    public UpdateStorageBoundary(string productRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productRoot);
        ProductRoot = Path.GetFullPath(productRoot);
    }

    public string ProductRoot { get; }

    public void EnsureContained(string candidatePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidatePath);
        var fullPath = Path.GetFullPath(candidatePath);
        var prefix = ProductRoot.TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!fullPath.Equals(ProductRoot, StringComparison.OrdinalIgnoreCase)
            && !fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new UpdateSecurityException(
                "Updater files must be inside the configured DesktopFolders storage directory.");
        }
    }
}
