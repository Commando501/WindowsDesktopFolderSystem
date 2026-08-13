namespace DesktopFolders.App.Tests;

internal static class TestCatalog
{
    public static IReadOnlyList<(string Name, Func<Task> Run)> All { get; } =
    [
        ("bootstrap creates defaults only when absent", BootstrapTests.CreatesDefaultsOnlyWhenAbsent),
        ("bootstrap preserves corrupt documents", BootstrapTests.PreservesCorruptDocuments),
        ("mapper round-trips editable fields", MapperTests.RoundTripsEditableFields),
        ("mapper preserves unplaced shortcuts", MapperTests.PreservesUnplacedShortcuts),
        ("save coordinator persists the latest snapshot", SaveCoordinatorTests.PersistsLatestSnapshot),
        ("launch policy preserves separate fields", LaunchPolicyTests.PreservesSeparateFields),
        ("launch policy rejects unsafe targets", LaunchPolicyTests.RejectsUnsafeTargets),
        ("unconfigured updates never download", ApplicationUpdateTests.UnconfiguredUpdatesNeverDownload),
        ("available updates return the exact verified installer", ApplicationUpdateTests.AvailableUpdatesReturnExactVerifiedInstaller),
        ("installer activation preserves the exact verified path", ApplicationUpdateTests.InstallerActivationPreservesExactPath)
    ];
}
