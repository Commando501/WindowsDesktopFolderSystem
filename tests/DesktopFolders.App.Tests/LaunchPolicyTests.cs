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
            "C:/Links/Editor.lnk",
            "--literal argument",
            "C:/Work");

        var accepted = ShortcutLaunchPolicy.TryCreateStartInfo(item, out var startInfo, out var error);

        TestSupport.Assert(accepted, error ?? "A valid shortcut was rejected.");
        var verifiedStartInfo = startInfo ?? throw new InvalidOperationException("No ProcessStartInfo was returned.");
        TestSupport.Assert(verifiedStartInfo.FileName == "C:/Links/Editor.lnk", "The .lnk itself was not preserved.");
        TestSupport.Assert(verifiedStartInfo.Arguments == "--literal argument", "Arguments were not kept separate.");
        TestSupport.Assert(verifiedStartInfo.WorkingDirectory == "C:/Work", "WorkingDirectory was not kept separate.");
        TestSupport.Assert(verifiedStartInfo.UseShellExecute, "Shell execution was not enabled.");
        TestSupport.Assert(string.IsNullOrEmpty(verifiedStartInfo.Verb), "The launch policy requested elevation.");
        return Task.CompletedTask;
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
}
