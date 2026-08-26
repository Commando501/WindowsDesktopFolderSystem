using System.Windows;
using DesktopFolders.App.Services;

namespace DesktopFolders.App.Tests;

internal static class ShortcutDropDataReaderTests
{
    public static Task ReadsFileDropPayloads()
    {
        var data = new DataObject();
        var paths = new[] { @"C:\Notes", @"C:\Readme.txt" };
        data.SetData(DataFormats.FileDrop, paths);

        var wasRead = ShortcutDropDataReader.TryRead(data, out var inputs);

        TestSupport.Assert(wasRead, "A FileDrop payload was not recognized.");
        TestSupport.Assert(inputs.Count == 2, "The FileDrop item count changed.");
        TestSupport.Assert(
            inputs.All(input => input.Kind == ShortcutImportInputKind.FileSystemPath),
            "A FileDrop item received the wrong import kind.");
        TestSupport.Assert(
            inputs.Select(input => input.Value).SequenceEqual(paths),
            "FileDrop order or values changed.");
        return Task.CompletedTask;
    }

    public static Task ReadsOneWebsiteAndPrefersFileDrop()
    {
        var websiteData = new DataObject();
        websiteData.SetData(DataFormats.UnicodeText, "  https://example.com/docs  ");

        var websiteWasRead = ShortcutDropDataReader.TryRead(websiteData, out var websiteInputs);

        TestSupport.Assert(websiteWasRead, "An HTTP website payload was not recognized.");
        TestSupport.Assert(websiteInputs.Count == 1, "Website input count changed.");
        TestSupport.Assert(
            websiteInputs[0] == new ShortcutImportInput(
                ShortcutImportInputKind.Website,
                "https://example.com/docs"),
            "Website payload classification changed.");

        var mixedData = new DataObject();
        mixedData.SetData(DataFormats.UnicodeText, "https://ignored.example/");
        mixedData.SetData(DataFormats.FileDrop, new[] { @"C:\Chosen.txt" });

        var mixedWasRead = ShortcutDropDataReader.TryRead(mixedData, out var mixedInputs);

        TestSupport.Assert(mixedWasRead, "A mixed payload was not recognized.");
        TestSupport.Assert(mixedInputs.Count == 1, "Mixed payload count changed.");
        TestSupport.Assert(
            mixedInputs[0] == new ShortcutImportInput(
                ShortcutImportInputKind.FileSystemPath,
                @"C:\Chosen.txt"),
            "FileDrop did not take precedence over text.");
        return Task.CompletedTask;
    }

    public static Task RejectsUnsupportedAndEmptyPayloads()
    {
        var unsupportedText = new DataObject();
        unsupportedText.SetData(DataFormats.UnicodeText, "ftp://example.com/file");
        var customData = new DataObject("DesktopFolders.Custom", "value");
        var emptyData = new DataObject();

        TestSupport.Assert(
            !ShortcutDropDataReader.TryRead(unsupportedText, out var unsupportedInputs)
            && unsupportedInputs.Count == 0,
            "Unsupported website text was accepted.");
        TestSupport.Assert(
            !ShortcutDropDataReader.TryRead(customData, out var customInputs)
            && customInputs.Count == 0,
            "A custom data format was accepted.");
        TestSupport.Assert(
            !ShortcutDropDataReader.TryRead(emptyData, out var emptyInputs)
            && emptyInputs.Count == 0,
            "An empty payload was accepted.");
        return Task.CompletedTask;
    }

    public static Task BoundsFileDropPayloads()
    {
        var paths = Enumerable.Range(0, ShortcutImportLimits.MaxInputs + 1)
            .Select(index => $@"C:\Drop\Item-{index}.txt")
            .ToArray();
        var data = new DataObject(DataFormats.FileDrop, paths);

        var wasRead = ShortcutDropDataReader.TryRead(data, out var inputs);

        TestSupport.Assert(wasRead, "An oversized FileDrop payload was not recognized.");
        TestSupport.Assert(
            inputs.Count == ShortcutImportLimits.MaxInputs + 1,
            "The data reader did not retain one bounded overflow signal.");
        TestSupport.Assert(inputs[0].Value == paths[0], "The bounded payload lost its first item.");
        TestSupport.Assert(
            inputs[^1].Value == paths[ShortcutImportLimits.MaxInputs],
            "The bounded payload did not retain the expected overflow signal.");
        var classified = new ShortcutImportService().Import(inputs);
        TestSupport.Assert(
            classified.Rejected.Any(rejection => rejection.Reason.Contains("first 256", StringComparison.Ordinal)),
            "The oversized FileDrop tail did not produce a bounded user-visible rejection.");
        return Task.CompletedTask;
    }
}
