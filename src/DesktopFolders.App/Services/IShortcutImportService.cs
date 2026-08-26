namespace DesktopFolders.App.Services;

public interface IShortcutImportService
{
    ShortcutImportBatch Import(IReadOnlyList<ShortcutImportInput> inputs);
}
