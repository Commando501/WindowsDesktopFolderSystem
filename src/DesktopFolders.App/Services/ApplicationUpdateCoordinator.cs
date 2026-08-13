using DesktopFolders.Update;

namespace DesktopFolders.App.Services;

public interface IApplicationUpdateGateway
{
    Task<UpdateCheckResult> CheckForUpdateAsync(
        SemanticVersion installedVersion,
        CancellationToken cancellationToken = default);

    Task<VerifiedInstaller> DownloadAndVerifyAsync(
        UpdateCandidate candidate,
        string localAppDataTempRoot,
        CancellationToken cancellationToken = default);

    Task AcceptVerifiedInstallerAsync(
        VerifiedInstaller installer,
        CancellationToken cancellationToken = default);
}

public sealed class UpdateClientGateway(UpdateClient client) : IApplicationUpdateGateway
{
    public Task<UpdateCheckResult> CheckForUpdateAsync(
        SemanticVersion installedVersion,
        CancellationToken cancellationToken = default) =>
        client.CheckForUpdateAsync(installedVersion, includePrereleases: false, cancellationToken);

    public Task<VerifiedInstaller> DownloadAndVerifyAsync(
        UpdateCandidate candidate,
        string localAppDataTempRoot,
        CancellationToken cancellationToken = default) =>
        client.DownloadAndVerifyAsync(candidate, localAppDataTempRoot, cancellationToken);

    public Task AcceptVerifiedInstallerAsync(
        VerifiedInstaller installer,
        CancellationToken cancellationToken = default) =>
        client.AcceptVerifiedInstallerAsync(installer, cancellationToken);
}

public enum ApplicationUpdatePreparationStatus
{
    Unconfigured,
    NoUpdate,
    ReadyToInstall
}

public sealed record ApplicationUpdatePreparation(
    ApplicationUpdatePreparationStatus Status,
    string Message,
    VerifiedInstaller? Installer = null);

public sealed class ApplicationUpdateCoordinator(
    IApplicationUpdateGateway gateway,
    SemanticVersion installedVersion,
    string localAppDataUpdateRoot)
{
    public async Task<ApplicationUpdatePreparation> PrepareAsync(
        CancellationToken cancellationToken = default)
    {
        var check = await gateway.CheckForUpdateAsync(installedVersion, cancellationToken)
            .ConfigureAwait(false);
        if (check.Status == UpdateCheckStatus.Unconfigured)
        {
            return new(
                ApplicationUpdatePreparationStatus.Unconfigured,
                "Updates disabled — GitHub repository not configured");
        }

        if (check.Status == UpdateCheckStatus.NoUpdate)
        {
            return new(ApplicationUpdatePreparationStatus.NoUpdate, "No update available");
        }

        var candidate = check.Candidate
            ?? throw new InvalidOperationException("The updater reported an available update without a candidate.");
        var installer = await gateway.DownloadAndVerifyAsync(
                candidate,
                localAppDataUpdateRoot,
                cancellationToken)
            .ConfigureAwait(false);
        return new(
            ApplicationUpdatePreparationStatus.ReadyToInstall,
            $"Update {installer.Version} downloaded and verified",
            installer);
    }

    public Task AcceptAsync(
        VerifiedInstaller installer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installer);
        return gateway.AcceptVerifiedInstallerAsync(installer, cancellationToken);
    }
}
