using System.IO;
using DesktopFolders.App.Services;
using DesktopFolders.Core.Domain;

namespace DesktopFolders.App.Tests;

internal static class ShortcutImportTests
{
    public static Task ClassifiesSupportedTargets() =>
        TestSupport.InTemporaryDirectory(directory =>
        {
            var folder = Path.Combine(directory, "Notes");
            var application = Path.Combine(directory, "Editor.exe");
            var windowsLink = Path.Combine(directory, "Pinned.lnk");
            var document = Path.Combine(directory, "Readme.txt");
            Directory.CreateDirectory(folder);
            File.WriteAllText(application, "application bytes");
            File.WriteAllText(windowsLink, "link bytes");
            File.WriteAllText(document, "document bytes");

            var result = new ShortcutImportService().Import(
            [
                new(ShortcutImportInputKind.FileSystemPath, folder),
                new(ShortcutImportInputKind.FileSystemPath, application),
                new(ShortcutImportInputKind.FileSystemPath, windowsLink),
                new(ShortcutImportInputKind.FileSystemPath, document),
                new(ShortcutImportInputKind.Website, "https://example.com/docs")
            ]);

            TestSupport.Assert(result.Rejected.Count == 0, "Supported targets were rejected.");
            TestSupport.Assert(result.Accepted.Count == 5, "Supported target count changed.");
            AssertShortcut(result.Accepted[0], "Notes", ShortcutTargetKind.Folder, folder, null);
            AssertShortcut(result.Accepted[1], "Editor", ShortcutTargetKind.Application, application, directory);
            AssertShortcut(result.Accepted[2], "Pinned", ShortcutTargetKind.Application, windowsLink, null);
            AssertShortcut(result.Accepted[3], "Readme", ShortcutTargetKind.File, document, null);
            AssertShortcut(result.Accepted[4], "example.com", ShortcutTargetKind.Website, "https://example.com/docs", null);
            return Task.CompletedTask;
        });

    public static Task RejectsUnsafeTargetsWithoutChangingFiles() =>
        TestSupport.InTemporaryDirectory(directory =>
        {
            var safeDocument = Path.Combine(directory, "keep.txt");
            var commandFile = Path.Combine(directory, "unsafe.cmd");
            var prohibitedShell = Path.Combine(directory, "cmd.exe");
            File.WriteAllText(safeDocument, "preserve me");
            File.WriteAllText(commandFile, "do not run");
            File.WriteAllText(prohibitedShell, "do not run");
            var originalBytes = File.ReadAllBytes(safeDocument);
            var originalWriteTime = File.GetLastWriteTimeUtc(safeDocument);

            var result = new ShortcutImportService().Import(
            [
                new(ShortcutImportInputKind.FileSystemPath, safeDocument),
                new(ShortcutImportInputKind.FileSystemPath, Path.Combine(directory, "missing.txt")),
                new(ShortcutImportInputKind.FileSystemPath, commandFile),
                new(ShortcutImportInputKind.FileSystemPath, prohibitedShell),
                new(ShortcutImportInputKind.FileSystemPath, "relative.txt"),
                new(ShortcutImportInputKind.Website, "ftp://example.com/file"),
                new(ShortcutImportInputKind.Website, "https://example.com/\u0001")
            ]);

            TestSupport.Assert(result.Accepted.Count == 1, "Unsafe inputs changed the accepted count.");
            TestSupport.Assert(result.Rejected.Count == 6, "Unsafe input rejection count changed.");
            TestSupport.Assert(
                result.Rejected.All(rejection => !string.IsNullOrWhiteSpace(rejection.Reason)),
                "An unsafe input lacked a rejection reason.");
            TestSupport.Assert(
                File.ReadAllBytes(safeDocument).SequenceEqual(originalBytes),
                "Classification changed target bytes.");
            TestSupport.Assert(
                File.GetLastWriteTimeUtc(safeDocument) == originalWriteTime,
                "Classification changed target metadata.");
            return Task.CompletedTask;
        });

    public static Task BoundsOversizedBatches()
    {
        var inputs = Enumerable.Range(0, 257)
            .Select(index => new ShortcutImportInput(
                ShortcutImportInputKind.Website,
                $"https://example.com/{index}"))
            .ToArray();

        var result = new ShortcutImportService().Import(inputs);

        TestSupport.Assert(result.Accepted.Count == 256, "The importer did not enforce its 256-input bound.");
        TestSupport.Assert(result.Rejected.Count == 1, "The oversized tail did not produce one bounded rejection.");
        return Task.CompletedTask;
    }

    private static void AssertShortcut(
        ShortcutDefinition shortcut,
        string name,
        ShortcutTargetKind kind,
        string target,
        string? workingDirectory)
    {
        TestSupport.Assert(shortcut.Name == name, $"Imported name changed for '{name}'.");
        TestSupport.Assert(shortcut.TargetKind == kind, $"Imported kind changed for '{name}'.");
        TestSupport.Assert(shortcut.Target == target, $"Imported target changed for '{name}'.");
        TestSupport.Assert(shortcut.Arguments is null, $"Imported arguments were invented for '{name}'.");
        TestSupport.Assert(shortcut.WorkingDirectory == workingDirectory, $"Imported working directory changed for '{name}'.");
    }
}
