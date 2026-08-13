using System.Reflection;
using System.IO;
using DesktopFolders.App.Services;

namespace DesktopFolders.App.Tests;

internal static class ApplicationDiagnosticsTests
{
    public static Task RecordsBoundedPrivacySafeEvents() =>
        TestSupport.InTemporaryDirectory(async appDataRoot =>
        {
            var diagnostics = CreateDiagnostics(appDataRoot);
            var sensitiveMessage = "https://example.test/private?token=secret --password hunter2";

            Record(diagnostics, "Startup", "Started");
            Record(diagnostics, "Save", "Failed", new InvalidOperationException(sensitiveMessage));

            var diagnosticsRoot = Path.Combine(appDataRoot, "diagnostics");
            var files = Directory.GetFiles(diagnosticsRoot, "*.log", SearchOption.TopDirectoryOnly);
            TestSupport.Assert(files.Length == 1, "Diagnostics did not use one bounded active log.");
            var contents = await File.ReadAllTextAsync(files[0]);
            TestSupport.Assert(contents.Contains("startup|started", StringComparison.Ordinal), "Startup context was not recorded.");
            TestSupport.Assert(contents.Contains("save|failed", StringComparison.Ordinal), "Save failure context was not recorded.");
            TestSupport.Assert(contents.Contains(nameof(InvalidOperationException), StringComparison.Ordinal), "The safe exception type was omitted.");
            TestSupport.Assert(!contents.Contains(sensitiveMessage, StringComparison.Ordinal), "A sensitive exception message was logged.");
            TestSupport.Assert(!contents.Contains("token=", StringComparison.OrdinalIgnoreCase), "A token-like value was logged.");
            TestSupport.Assert(!contents.Contains("password", StringComparison.OrdinalIgnoreCase), "A password-like value was logged.");
        });

    public static Task RotatesWithinAStorageBound() =>
        TestSupport.InTemporaryDirectory(appDataRoot =>
        {
            var diagnostics = CreateDiagnostics(appDataRoot);
            for (var index = 0; index < 12_000; index++)
            {
                Record(diagnostics, "Update", "Started");
            }

            var diagnosticsRoot = Path.Combine(appDataRoot, "diagnostics");
            var files = Directory.GetFiles(diagnosticsRoot, "*.log", SearchOption.TopDirectoryOnly);
            var totalBytes = files.Sum(path => new FileInfo(path).Length);
            TestSupport.Assert(files.Length <= 5, "Diagnostics retained too many rotated files.");
            TestSupport.Assert(totalBytes <= 512 * 1024, "Diagnostics exceeded the bounded local storage budget.");
            TestSupport.Assert(
                Directory.GetFiles(appDataRoot, "*.log", SearchOption.TopDirectoryOnly).Length == 0,
                "Diagnostics escaped the product diagnostics directory.");
            return Task.CompletedTask;
        });

    private static object CreateDiagnostics(string appDataRoot)
    {
        var type = typeof(ApplicationUpdateCoordinator).Assembly.GetType(
            "DesktopFolders.App.Services.LocalDiagnosticLog",
            throwOnError: false);
        TestSupport.Assert(type is not null, "LocalDiagnosticLog has not been implemented.");
        var factory = type!.GetMethod(
            "Create",
            BindingFlags.Public | BindingFlags.Static,
            binder: null,
            types: [typeof(string)],
            modifiers: null);
        TestSupport.Assert(factory is not null, "LocalDiagnosticLog.Create(string) is unavailable.");
        return factory!.Invoke(null, [appDataRoot])
            ?? throw new InvalidOperationException("The diagnostics factory returned null.");
    }

    private static void Record(object diagnostics, string eventName, string outcomeName, Exception? exception = null)
    {
        var method = diagnostics.GetType().GetMethod("Record", BindingFlags.Public | BindingFlags.Instance);
        TestSupport.Assert(method is not null, "LocalDiagnosticLog.Record is unavailable.");
        var parameters = method!.GetParameters();
        TestSupport.Assert(parameters.Length == 3, "LocalDiagnosticLog.Record has an unexpected contract.");
        var diagnosticEvent = Enum.Parse(parameters[0].ParameterType, eventName);
        var outcome = Enum.Parse(parameters[1].ParameterType, outcomeName);
        method.Invoke(diagnostics, [diagnosticEvent, outcome, exception]);
    }
}
