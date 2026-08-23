using System.IO;
using System.Runtime.InteropServices;
using DesktopFolders.App.Services;
using DesktopFolders.App.ViewModels;
using DesktopFolders.Core.Domain;
using System.Windows.Media;

namespace DesktopFolders.App.Tests;

internal static class LaunchPolicyTests
{
    public static Task PreservesSeparateFields()
    {
        var item = Shortcut(
            ShortcutTargetKind.Application,
            "C:/Tools/Editor.exe",
            "--literal argument",
            "C:/Work");

        var accepted = ShortcutLaunchPolicy.TryCreateStartInfo(item, out var startInfo, out var error);

        TestSupport.Assert(accepted, error ?? "A valid shortcut was rejected.");
        var verifiedStartInfo = startInfo ?? throw new InvalidOperationException("No ProcessStartInfo was returned.");
        TestSupport.Assert(verifiedStartInfo.FileName == "C:/Tools/Editor.exe", "The application target changed.");
        TestSupport.Assert(verifiedStartInfo.Arguments == "--literal argument", "Arguments were not kept separate.");
        TestSupport.Assert(verifiedStartInfo.WorkingDirectory == "C:/Work", "WorkingDirectory was not kept separate.");
        TestSupport.Assert(verifiedStartInfo.UseShellExecute, "Shell execution was not enabled.");
        TestSupport.Assert(string.IsNullOrEmpty(verifiedStartInfo.Verb), "The launch policy requested elevation.");
        return Task.CompletedTask;
    }

    public static async Task ResolvesSafeWindowsLinksWithEmbeddedFields()
    {
        await TestSupport.InTemporaryDirectory(async root =>
        {
            var target = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            TestSupport.Assert(File.Exists(target), "The Windows test executable was not found.");
            var link = Path.Combine(root, "Notepad.lnk");
            CreateWindowsShortcut(link, target, "--embedded-argument", root);

            var accepted = ShortcutLaunchPolicy.TryCreateStartInfo(
                Shortcut(ShortcutTargetKind.Application, link),
                out var startInfo,
                out var error);

            TestSupport.Assert(accepted, error ?? "A safe Windows shortcut was rejected.");
            var verifiedStartInfo = startInfo ?? throw new InvalidOperationException("No ProcessStartInfo was returned.");
            TestSupport.Assert(
                string.Equals(verifiedStartInfo.FileName, target, StringComparison.OrdinalIgnoreCase),
                "The Windows shortcut was not resolved to its executable.");
            TestSupport.Assert(verifiedStartInfo.Arguments == "--embedded-argument", "Embedded shortcut arguments were not preserved.");
            TestSupport.Assert(verifiedStartInfo.WorkingDirectory == root, "Embedded shortcut working directory was not preserved.");
            TestSupport.Assert(!verifiedStartInfo.UseShellExecute, "The resolved executable would re-open the unvalidated link through ShellExecute.");
        });
    }

    public static async Task RejectsWindowsLinksResolvingToProhibitedShells()
    {
        await TestSupport.InTemporaryDirectory(async root =>
        {
            var shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            TestSupport.Assert(File.Exists(shell), "The Windows PowerShell executable was not found.");
            var link = Path.Combine(root, "PowerShell.lnk");
            CreateWindowsShortcut(link, shell, "-NoProfile", root);

            var accepted = ShortcutLaunchPolicy.TryCreateStartInfo(
                Shortcut(ShortcutTargetKind.Application, link),
                out _,
                out _);

            TestSupport.Assert(!accepted, "Launch policy accepted a .lnk whose embedded target is PowerShell.");
        });
    }

    public static async Task ResolvesNestedWindowsLinksBeforeDirectLaunch()
    {
        await TestSupport.InTemporaryDirectory(async root =>
        {
            var target = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            TestSupport.Assert(File.Exists(target), "The Windows test executable was not found.");
            var nestedLink = Path.Combine(root, "Nested.lnk");
            var outerLink = Path.Combine(root, "Outer.lnk");
            CreateWindowsShortcut(nestedLink, target, string.Empty, root);
            CreateWindowsShortcut(outerLink, nestedLink, string.Empty, root);

            var accepted = ShortcutLaunchPolicy.TryCreateStartInfo(
                Shortcut(ShortcutTargetKind.Application, outerLink),
                out var startInfo,
                out var error);

            TestSupport.Assert(accepted, error ?? "A nested Windows shortcut was rejected.");
            var verifiedStartInfo = startInfo ?? throw new InvalidOperationException("No ProcessStartInfo was returned.");
            TestSupport.Assert(
                string.Equals(verifiedStartInfo.FileName, target, StringComparison.OrdinalIgnoreCase),
                "The nested Windows shortcut was not resolved to its final executable.");
            TestSupport.Assert(!verifiedStartInfo.UseShellExecute, "The nested link would be handed back to ShellExecute after validation.");
        });
    }

    public static Task RejectsUnsafeTargets()
    {
        TestSupport.Assert(
            !ShortcutLaunchPolicy.TryCreateStartInfo(Shortcut(ShortcutTargetKind.Command, "whoami"), out _, out _),
            "A command shortcut was accepted.");
        TestSupport.Assert(
            !ShortcutLaunchPolicy.TryCreateStartInfo(Shortcut(ShortcutTargetKind.Website, "ftp://example.test/file"), out _, out _),
            "A non-HTTP website was accepted.");
        TestSupport.Assert(
            ShortcutLaunchPolicy.TryCreateStartInfo(Shortcut(ShortcutTargetKind.Website, "https://example.test/path"), out _, out _),
            "An HTTPS website was rejected.");
        foreach (var target in new[]
        {
            @"C:\Windows\System32\cmd.exe",
            @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe",
            @"C:\Tools\pwsh.exe"
        })
        {
            TestSupport.Assert(
                !ShortcutLaunchPolicy.TryCreateStartInfo(
                    Shortcut(ShortcutTargetKind.Application, target),
                    out _,
                    out _),
                $"Unsafe application target '{target}' was accepted.");
        }
        TestSupport.Assert(
            !ShortcutLaunchPolicy.TryCreateStartInfo(
                Shortcut(ShortcutTargetKind.File, @"C:\Tools\run.ps1"),
                out _,
                out _),
            "A PowerShell script file target was accepted.");
        return Task.CompletedTask;
    }

    private static DesktopItemViewModel Shortcut(
        ShortcutTargetKind kind,
        string target,
        string? arguments = null,
        string? workingDirectory = null) =>
        new(
            Guid.NewGuid(),
            "Target",
            DesktopItemKind.Shortcut,
            "T",
            Brushes.Blue,
            targetKind: kind,
            target: target,
            arguments: arguments,
            workingDirectory: workingDirectory);

    private static void CreateWindowsShortcut(string path, string target, string arguments, string workingDirectory)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows shortcut automation is unavailable.");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("Windows shortcut automation could not be created.");
            shortcut = ((dynamic)shell).CreateShortcut(path);
            ((dynamic)shortcut).TargetPath = target;
            ((dynamic)shortcut).Arguments = arguments;
            ((dynamic)shortcut).WorkingDirectory = workingDirectory;
            ((dynamic)shortcut).Save();
        }
        finally
        {
            ReleaseComObject(shortcut);
            ReleaseComObject(shell);
        }
    }

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}
