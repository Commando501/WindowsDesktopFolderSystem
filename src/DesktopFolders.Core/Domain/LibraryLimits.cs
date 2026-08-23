namespace DesktopFolders.Core.Domain;

public static class LibraryLimits
{
    public const int MaxJsonBytes = 4 * 1024 * 1024;
    public const int MaxFolders = 1_024;
    public const int MaxShortcuts = 8_192;
    public const int MaxPlacementsPerFolder = 8_192;
    public const int MaxTotalPlacements = 32_768;
    public const int MaxNameLength = 256;
    public const int MaxTargetLength = 2_048;
    public const int MaxArgumentsLength = 4_096;
    public const int MaxWorkingDirectoryLength = 1_024;
    public const int MaxAssetPathLength = 1_024;
    public const int MaxColumns = 64;
    public const double MinIconSize = 16;
    public const double MaxIconSize = 512;
    public const double MaxCoordinateMagnitude = 1_000_000;
}
