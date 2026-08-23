using System.Globalization;
using System.IO;
using System.Text;

namespace DesktopFolders.App.Services;

public enum DiagnosticEvent
{
    Startup,
    LibraryLoad,
    LibraryRecovery,
    Save,
    Update,
    InstallerLaunch
}

public enum DiagnosticOutcome
{
    Started,
    Succeeded,
    Recovered,
    Failed,
    Cancelled
}

public sealed class LocalDiagnosticLog
{
    private const long MaximumFileBytes = 64 * 1024;
    private const int MaximumFileCount = 5;
    private readonly string _diagnosticsRoot;
    private readonly string _activePath;
    private readonly object _sync = new();

    private LocalDiagnosticLog(string appDataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDataRoot);
        var fullRoot = Path.GetFullPath(appDataRoot);
        _diagnosticsRoot = Path.Combine(fullRoot, "diagnostics");
        _activePath = Path.Combine(_diagnosticsRoot, "desktop-folders.log");
        Directory.CreateDirectory(_diagnosticsRoot);
    }

    public static LocalDiagnosticLog Create(string appDataRoot) => new(appDataRoot);

    public void Record(
        DiagnosticEvent diagnosticEvent,
        DiagnosticOutcome outcome,
        Exception? exception = null)
    {
        var exceptionType = exception is null ? string.Empty : $"|{exception.GetType().Name}";
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTimeOffset.UtcNow:O}|{diagnosticEvent.ToString().ToLowerInvariant()}|{outcome.ToString().ToLowerInvariant()}{exceptionType}{Environment.NewLine}");
        var lineBytes = Encoding.UTF8.GetByteCount(line);

        try
        {
            lock (_sync)
            {
                Directory.CreateDirectory(_diagnosticsRoot);
                if (File.Exists(_activePath)
                    && new FileInfo(_activePath).Length + lineBytes > MaximumFileBytes)
                {
                    Rotate();
                }

                File.AppendAllText(_activePath, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must never prevent the local companion from starting or saving.
        }
    }

    private void Rotate()
    {
        var oldestPath = GetArchivePath(MaximumFileCount - 1);
        if (File.Exists(oldestPath))
        {
            File.Delete(oldestPath);
        }

        for (var index = MaximumFileCount - 2; index >= 1; index--)
        {
            var source = GetArchivePath(index);
            if (File.Exists(source))
            {
                File.Move(source, GetArchivePath(index + 1));
            }
        }

        File.Move(_activePath, GetArchivePath(1));
    }

    private string GetArchivePath(int index) =>
        Path.Combine(_diagnosticsRoot, $"desktop-folders.{index}.log");
}
