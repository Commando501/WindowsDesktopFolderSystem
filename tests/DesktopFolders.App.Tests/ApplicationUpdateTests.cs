using System.IO;
using DesktopFolders.App.Services;
using DesktopFolders.Update;

namespace DesktopFolders.App.Tests;

internal static class ApplicationUpdateTests
{
    public static async Task UnconfiguredUpdatesNeverDownload()
    {
        var gateway = new RecordingUpdateGateway(new(UpdateCheckStatus.Unconfigured));
        var coordinator = new ApplicationUpdateCoordinator(
            gateway,
            SemanticVersion.Parse("1.2.3"),
            @"C:\Users\Example\AppData\Local\DesktopFolders\updates");

        var result = await coordinator.PrepareAsync();

        TestSupport.Assert(
            result.Status == ApplicationUpdatePreparationStatus.Unconfigured,
            "An unconfigured repository was not surfaced explicitly.");
        TestSupport.Assert(gateway.DownloadCalls == 0, "An unconfigured repository attempted a download.");
    }

    public static async Task AvailableUpdatesReturnExactVerifiedInstaller()
    {
        var version = SemanticVersion.Parse("1.3.0");
        var releaseUri = new Uri("https://github.com/example/project/releases/tag/v1.3.0");
        var installerUri = new Uri("https://github.com/example/project/releases/download/v1.3.0/DesktopFolders-Setup-1.3.0.exe");
        var manifest = new ReleaseManifest(
            version,
            releaseUri,
            "DesktopFolders-Setup-1.3.0.exe",
            new string('a', 64),
            42);
        var candidate = new UpdateCandidate(17, version, releaseUri, installerUri, manifest);
        var verified = new VerifiedInstaller(
            @"C:\Users\Example\AppData\Local\DesktopFolders\updates\DesktopFolders-update-exact.exe",
            17,
            version);
        var gateway = new RecordingUpdateGateway(
            new(UpdateCheckStatus.UpdateAvailable, candidate),
            verified);
        const string updateRoot = @"C:\Users\Example\AppData\Local\DesktopFolders\updates";
        var coordinator = new ApplicationUpdateCoordinator(
            gateway,
            SemanticVersion.Parse("1.2.3"),
            updateRoot);

        var result = await coordinator.PrepareAsync();

        TestSupport.Assert(
            result.Status == ApplicationUpdatePreparationStatus.ReadyToInstall,
            "A verified update was not marked ready to install.");
        TestSupport.Assert(
            ReferenceEquals(result.Installer, verified),
            "The coordinator replaced the updater's verified-installer result.");
        TestSupport.Assert(
            ReferenceEquals(gateway.DownloadedCandidate, candidate) && gateway.DownloadRoot == updateRoot,
            "The candidate or caller-supplied update root changed before download.");
    }

    public static Task InstallerActivationPreservesExactPath() =>
        TestSupport.InTemporaryDirectory(async directory =>
        {
            var exactPath = Path.Combine(directory, "DesktopFolders verified installer.exe");
            await File.WriteAllBytesAsync(exactPath, [0x4d, 0x5a]);
            var installer = new VerifiedInstaller(exactPath, 23, SemanticVersion.Parse("2.0.0"));

            var accepted = VerifiedInstallerLaunchPolicy.TryCreateStartInfo(
                installer,
                out var startInfo,
                out var error);

            TestSupport.Assert(accepted, error ?? "The verified installer was rejected.");
            var verifiedStartInfo = startInfo ?? throw new InvalidOperationException("No ProcessStartInfo was returned.");
            TestSupport.Assert(verifiedStartInfo.FileName == exactPath, "The verified installer path changed.");
            TestSupport.Assert(string.IsNullOrEmpty(verifiedStartInfo.Arguments), "Unexpected installer arguments were added.");
            TestSupport.Assert(verifiedStartInfo.UseShellExecute, "The installer was not launched through the Windows shell.");
            TestSupport.Assert(string.IsNullOrEmpty(verifiedStartInfo.Verb), "The installer launch requested elevation.");
        });

    public static async Task AcceptanceUsesTheExactVerifiedInstaller()
    {
        var version = SemanticVersion.Parse("2.1.0");
        var verified = new VerifiedInstaller(
            @"C:\Users\Example\AppData\Local\DesktopFolders\updates\DesktopFolders-update-exact.exe",
            29,
            version);
        var gateway = new RecordingUpdateGateway(new(UpdateCheckStatus.NoUpdate));
        var coordinator = new ApplicationUpdateCoordinator(
            gateway,
            SemanticVersion.Parse("2.0.0"),
            @"C:\Users\Example\AppData\Local\DesktopFolders\updates");
        var accept = typeof(ApplicationUpdateCoordinator).GetMethod(
            "AcceptAsync",
            [typeof(VerifiedInstaller), typeof(CancellationToken)]);
        TestSupport.Assert(accept is not null, "Application update acceptance has not been integrated.");

        var task = accept!.Invoke(coordinator, [verified, CancellationToken.None]) as Task
            ?? throw new InvalidOperationException("Update acceptance did not return a Task.");
        await task;

        TestSupport.Assert(
            ReferenceEquals(gateway.AcceptedInstaller, verified),
            "The exact verified-installer result was replaced before acceptance.");
    }

    private sealed class RecordingUpdateGateway(
        UpdateCheckResult checkResult,
        VerifiedInstaller? verifiedInstaller = null) : IApplicationUpdateGateway
    {
        public int DownloadCalls { get; private set; }
        public UpdateCandidate? DownloadedCandidate { get; private set; }
        public string? DownloadRoot { get; private set; }
        public VerifiedInstaller? AcceptedInstaller { get; private set; }

        public Task<UpdateCheckResult> CheckForUpdateAsync(
            SemanticVersion installedVersion,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(checkResult);

        public Task<VerifiedInstaller> DownloadAndVerifyAsync(
            UpdateCandidate candidate,
            string localAppDataTempRoot,
            CancellationToken cancellationToken = default)
        {
            DownloadCalls++;
            DownloadedCandidate = candidate;
            DownloadRoot = localAppDataTempRoot;
            return Task.FromResult(
                verifiedInstaller ?? throw new InvalidOperationException("No verified installer was configured."));
        }

        public Task AcceptVerifiedInstallerAsync(
            VerifiedInstaller installer,
            CancellationToken cancellationToken = default)
        {
            AcceptedInstaller = installer;
            return Task.CompletedTask;
        }
    }
}
