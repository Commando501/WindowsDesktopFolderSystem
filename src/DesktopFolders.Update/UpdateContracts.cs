namespace DesktopFolders.Update;

public sealed record UpdateRepositoryConfiguration(string Owner, string Repository)
{
    public static UpdateRepositoryConfiguration BuildDefault { get; } =
        new("Commando501", "WindowsDesktopFolderSystem");
    public bool IsConfigured => IsSegment(Owner) && IsSegment(Repository) &&
                                !Owner.Equals("OWNER", StringComparison.OrdinalIgnoreCase) &&
                                !Repository.Equals("REPOSITORY", StringComparison.OrdinalIgnoreCase);
    private static bool IsSegment(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 100 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
}

public sealed class UpdateClientOptions
{
    public long MaxApiResponseBytes { get; init; } = 1024 * 1024;
    public long MaxDownloadBytes { get; init; } = 512L * 1024 * 1024;
    public int MaxRedirects { get; init; } = 5;
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan StaleFileAge { get; init; } = TimeSpan.FromDays(2);
}

public enum UpdateCheckStatus { Unconfigured, NoUpdate, UpdateAvailable }
public sealed record UpdateCheckResult(UpdateCheckStatus Status, UpdateCandidate? Candidate = null);
public sealed record UpdateCandidate(long ReleaseId, SemanticVersion Version, Uri ReleasePage, Uri InstallerUri, ReleaseManifest Manifest);
public sealed record VerifiedInstaller(string InstallerPath, long ReleaseId, SemanticVersion Version)
{
    internal long VerifiedSizeBytes { get; init; }
    internal string VerifiedSha256 { get; init; } = string.Empty;
}
public sealed record UpdateAcceptanceState(SemanticVersion HighestVersion, long HighestReleaseId);

public interface IUpdateStateStore
{
    ValueTask<UpdateAcceptanceState?> LoadAsync(CancellationToken cancellationToken = default);
    ValueTask SaveAsync(UpdateAcceptanceState state, CancellationToken cancellationToken = default);
}

public static class UpdateAcceptancePolicy
{
    public static bool IsRejected(SemanticVersion version, long releaseId, UpdateAcceptanceState? state) =>
        state is not null && (version <= state.HighestVersion || releaseId <= state.HighestReleaseId);
}

public class UpdateException(string message, Exception? inner = null) : Exception(message, inner);
public sealed class UpdateProtocolException(string message, Exception? inner = null) : UpdateException(message, inner);
public sealed class UpdateSecurityException(string message, Exception? inner = null) : UpdateException(message, inner);
public sealed class UpdateNetworkException(string message, Exception? inner = null) : UpdateException(message, inner);
