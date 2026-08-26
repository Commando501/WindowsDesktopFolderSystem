using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Persistence;
using DesktopFolders.Update;

namespace DesktopFolders.App;

public partial class App : Application
{
    private LibrarySaveCoordinator? _saveCoordinator;
    private MainWindowViewModel? _viewModel;
    private UpdateClient? _updateClient;
    private LocalDiagnosticLog? _diagnostics;
    private readonly CancellationTokenSource _shutdownCancellation = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopFolders");
        var assetRoot = Path.Combine(appDataRoot, "assets");
        var updateRoot = Path.Combine(appDataRoot, "updates");
        var libraryPath = Path.Combine(appDataRoot, "library.json");
        try
        {
            _diagnostics = LocalDiagnosticLog.Create(appDataRoot);
            _diagnostics.Record(DiagnosticEvent.Startup, DiagnosticOutcome.Started);
            Directory.CreateDirectory(assetRoot);
            Directory.CreateDirectory(updateRoot);
            var store = new JsonLibraryStore(assetRoot);
            var loaded = await new LibraryBootstrapper(store).LoadOrCreateAsync(libraryPath);
            _diagnostics.Record(DiagnosticEvent.LibraryLoad, DiagnosticOutcome.Succeeded);
            if (loaded.Source == LibraryLoadSource.RecoveredBackup)
            {
                _diagnostics.Record(DiagnosticEvent.LibraryRecovery, DiagnosticOutcome.Recovered);
            }
            var initialStatus = loaded.CreatedDefault
                ? "Created your local desktop-folder library"
                : loaded.Source == LibraryLoadSource.RecoveredBackup
                    ? "Recovered the library from its last-known-good backup"
                    : "Ready";
            var graph = LibraryViewModelMapper.ToViewModels(loaded.Library);
            _viewModel = new(
                graph,
                new ShortcutLauncher(),
                new ShortcutCreationService(),
                new ShortcutImportService(),
                initialStatus);
            _saveCoordinator = new(store, libraryPath);
            _saveCoordinator.SaveFailed += OnSaveFailed;
            _viewModel.LibraryChanged += OnLibraryChanged;

            var window = new MainWindow(_viewModel);
            MainWindow = window;
            window.Show();
            _diagnostics.Record(DiagnosticEvent.Startup, DiagnosticOutcome.Succeeded);

            await PrepareUpdateAsync(updateRoot, _shutdownCancellation.Token);
        }
        catch (LibraryLoadException exception)
        {
            _diagnostics?.Record(DiagnosticEvent.LibraryLoad, DiagnosticOutcome.Failed, exception);
            _diagnostics?.Record(DiagnosticEvent.Startup, DiagnosticOutcome.Failed, exception);
            MessageBox.Show(
                "Desktop Folders could not load either the library or its backup. "
                + "Your existing files were not overwritten. Restore a known-good library or backup before starting again.",
                "Desktop Folders could not start",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
        catch (Exception exception)
        {
            _diagnostics?.Record(DiagnosticEvent.Startup, DiagnosticOutcome.Failed, exception);
            MessageBox.Show(
                "Desktop Folders could not initialize its local data. No shortcut targets were changed.",
                "Desktop Folders could not start",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shutdownCancellation.Cancel();
        if (_viewModel is not null)
        {
            _viewModel.LibraryChanged -= OnLibraryChanged;
        }
        if (_saveCoordinator is not null)
        {
            _saveCoordinator.SaveFailed -= OnSaveFailed;
            try
            {
                _saveCoordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                _diagnostics?.Record(DiagnosticEvent.Save, DiagnosticOutcome.Failed, exception);
                MessageBox.Show(
                    "The latest Desktop Folders changes could not be saved. "
                    + "The previous validated library remains available.",
                    "Desktop Folders save failed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
        _updateClient?.Dispose();
        _shutdownCancellation.Dispose();
        base.OnExit(e);
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (_viewModel is null || _saveCoordinator is null)
        {
            return;
        }
        try
        {
            _diagnostics?.Record(DiagnosticEvent.Save, DiagnosticOutcome.Started);
            _saveCoordinator.RequestSave(_viewModel.CreateSnapshot());
        }
        catch (Exception exception)
        {
            _diagnostics?.Record(DiagnosticEvent.Save, DiagnosticOutcome.Failed, exception);
            _viewModel.ReportPersistenceFailure();
        }
    }

    private void OnSaveFailed(Exception exception)
    {
        _diagnostics?.Record(DiagnosticEvent.Save, DiagnosticOutcome.Failed, exception);
        Dispatcher.Invoke(() => _viewModel?.ReportPersistenceFailure());
    }

    private async Task PrepareUpdateAsync(string updateRoot, CancellationToken cancellationToken)
    {
        if (_viewModel is null)
        {
            return;
        }

        try
        {
            _diagnostics?.Record(DiagnosticEvent.Update, DiagnosticOutcome.Started);
            _updateClient = UpdateClient.CreateForLocalAppData(
                UpdateRepositoryConfiguration.BuildDefault,
                "DesktopFolders");
            var coordinator = new ApplicationUpdateCoordinator(
                new UpdateClientGateway(_updateClient),
                GetInstalledVersion(),
                updateRoot);
            var result = await coordinator.PrepareAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _diagnostics?.Record(DiagnosticEvent.Update, DiagnosticOutcome.Succeeded);
            _viewModel.ReportUpdateStatus(result.Message);

            if (result is not
                {
                    Status: ApplicationUpdatePreparationStatus.ReadyToInstall,
                    Installer: not null
                })
            {
                return;
            }

            var response = MessageBox.Show(
                $"Desktop Folders {result.Installer.Version} was downloaded and its size and SHA-256 were verified. "
                + "This integrity check does not prove publisher identity. Close Desktop Folders and launch this exact installer now?",
                "Install verified update?",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (response != MessageBoxResult.Yes)
            {
                _diagnostics?.Record(DiagnosticEvent.Update, DiagnosticOutcome.Cancelled);
                _viewModel.ReportUpdateStatus($"Update {result.Installer.Version} is verified but not installed");
                return;
            }

            await coordinator.AcceptAsync(result.Installer, cancellationToken);
            LaunchVerifiedInstaller(result.Installer);
        }
        catch (Exception exception) when (exception is UpdateException or InvalidOperationException)
        {
            _diagnostics?.Record(DiagnosticEvent.Update, DiagnosticOutcome.Failed, exception);
            _viewModel.ReportUpdateStatus($"Update unavailable: {exception.Message}");
        }
        catch (Exception exception) when (
            cancellationToken.IsCancellationRequested
            && exception is OperationCanceledException or ObjectDisposedException)
        {
            _diagnostics?.Record(DiagnosticEvent.Update, DiagnosticOutcome.Cancelled, exception);
            // The main window closed while the background update operation was still active.
        }
    }

    private void LaunchVerifiedInstaller(VerifiedInstaller installer)
    {
        if (!VerifiedInstallerLaunchPolicy.TryCreateStartInfo(installer, out var startInfo, out var error))
        {
            _diagnostics?.Record(DiagnosticEvent.InstallerLaunch, DiagnosticOutcome.Failed);
            _viewModel?.ReportUpdateStatus(error ?? "The verified installer could not be launched.");
            return;
        }

        try
        {
            _diagnostics?.Record(DiagnosticEvent.InstallerLaunch, DiagnosticOutcome.Started);
            Process.Start(startInfo!);
            _diagnostics?.Record(DiagnosticEvent.InstallerLaunch, DiagnosticOutcome.Succeeded);
            Shutdown();
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _diagnostics?.Record(DiagnosticEvent.InstallerLaunch, DiagnosticOutcome.Failed, exception);
            _viewModel?.ReportUpdateStatus($"The verified installer could not be launched: {exception.Message}");
        }
    }

    private static SemanticVersion GetInstalledVersion()
    {
        var versionText = typeof(App).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        return SemanticVersion.TryParse(versionText, out var version)
            ? version
            : throw new InvalidOperationException("The installed application version is not valid semantic version metadata.");
    }
}
