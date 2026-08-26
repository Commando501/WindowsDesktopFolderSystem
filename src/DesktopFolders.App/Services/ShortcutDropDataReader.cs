using System.Windows;

namespace DesktopFolders.App.Services;

public static class ShortcutDropDataReader
{
    // The importer classifies MaxInputs and converts the extra item into one
    // bounded rejection that reports an oversized tail without retaining it.
    private const int MaxPayloadInputs = ShortcutImportLimits.MaxInputs + 1;

    public static bool TryRead(
        IDataObject data,
        out IReadOnlyList<ShortcutImportInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.GetDataPresent(DataFormats.FileDrop, autoConvert: false)
            && data.GetData(DataFormats.FileDrop, autoConvert: false) is string[] paths)
        {
            inputs = paths
                .Take(MaxPayloadInputs)
                .Select(path => new ShortcutImportInput(
                    ShortcutImportInputKind.FileSystemPath,
                    path))
                .ToArray();
            return inputs.Count > 0;
        }

        if (data.GetDataPresent(DataFormats.UnicodeText, autoConvert: false)
            && data.GetData(DataFormats.UnicodeText, autoConvert: false) is string text)
        {
            var value = text.Trim();
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                inputs =
                [
                    new ShortcutImportInput(ShortcutImportInputKind.Website, value)
                ];
                return true;
            }
        }

        inputs = Array.Empty<ShortcutImportInput>();
        return false;
    }
}
