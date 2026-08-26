namespace DesktopFolders.App.Tests;

internal static class TestCatalog
{
    public static IReadOnlyList<(string Name, Func<Task> Run)> All { get; } =
    [
        ("bootstrap creates defaults only when absent", BootstrapTests.CreatesDefaultsOnlyWhenAbsent),
        ("bootstrap preserves corrupt documents", BootstrapTests.PreservesCorruptDocuments),
        ("mapper round-trips editable fields", MapperTests.RoundTripsEditableFields),
        ("mapper preserves unplaced shortcuts", MapperTests.PreservesUnplacedShortcuts),
        ("folder creation uses the active container", LibraryEditingTests.CreatesFoldersInTheActiveContainer),
        ("items rename and shortcuts edit safely", LibraryEditingTests.RenamesItemsAndSafelyEditsShortcuts),
        ("oversized shortcut fields leave snapshots unchanged", LibraryEditingTests.RejectsOversizedShortcutFieldsWithoutChangingSnapshot),
        ("library structure removal requires confirmation", LibraryEditingTests.RemovesLibraryStructureOnlyAfterConfirmation),
        ("save coordinator persists the latest snapshot", SaveCoordinatorTests.PersistsLatestSnapshot),
        ("save coordinator persists after its debounce without flushing", SaveCoordinatorTests.PersistsAfterDebounceWithoutExplicitFlush),
        ("launch policy preserves separate fields", LaunchPolicyTests.PreservesSeparateFields),
        ("launch policy resolves safe Windows links", LaunchPolicyTests.ResolvesSafeWindowsLinksWithEmbeddedFields),
        ("launch policy rejects links that resolve to prohibited shells", LaunchPolicyTests.RejectsWindowsLinksResolvingToProhibitedShells),
        ("launch policy resolves nested Windows links before direct launch", LaunchPolicyTests.ResolvesNestedWindowsLinksBeforeDirectLaunch),
        ("launch policy rejects unsafe targets", LaunchPolicyTests.RejectsUnsafeTargets),
        ("unconfigured updates never download", ApplicationUpdateTests.UnconfiguredUpdatesNeverDownload),
        ("available updates return the exact verified installer", ApplicationUpdateTests.AvailableUpdatesReturnExactVerifiedInstaller),
        ("installer activation preserves the exact verified path", ApplicationUpdateTests.InstallerActivationPreservesExactPath),
        ("update acceptance uses the exact verified installer", ApplicationUpdateTests.AcceptanceUsesTheExactVerifiedInstaller),
        ("diagnostics record bounded privacy-safe events", ApplicationDiagnosticsTests.RecordsBoundedPrivacySafeEvents),
        ("diagnostics rotate within a storage bound", ApplicationDiagnosticsTests.RotatesWithinAStorageBound),
        ("window positioning uses selected-monitor DPI", WindowPositioningTests.UsesTheSelectedMonitorAndItsDpi),
        ("shortcut import classifies supported targets", ShortcutImportTests.ClassifiesSupportedTargets),
        ("shortcut import rejects unsafe targets without changing files", ShortcutImportTests.RejectsUnsafeTargetsWithoutChangingFiles),
        ("shortcut import bounds oversized batches", ShortcutImportTests.BoundsOversizedBatches),
        ("shortcut drop reader reads file payloads", ShortcutDropDataReaderTests.ReadsFileDropPayloads),
        ("shortcut drop reader reads one website and prefers files", ShortcutDropDataReaderTests.ReadsOneWebsiteAndPrefersFileDrop),
        ("shortcut drop reader rejects unsupported payloads", ShortcutDropDataReaderTests.RejectsUnsupportedAndEmptyPayloads),
        ("shortcut drop reader bounds file payloads", ShortcutDropDataReaderTests.BoundsFileDropPayloads),
        ("shortcut batch import is stable and validator-clean", ShortcutBatchImportTests.ImportsOneStableValidatedBatch),
        ("shortcut batch import requires a folder and skips duplicates", ShortcutBatchImportTests.RequiresAnActiveFolderAndSkipsCanonicalDuplicates),
        ("shortcut batch import enforces library limits", ShortcutBatchImportTests.EnforcesAllLibraryCapacityLimits),
        ("shortcut batch import formats private bounded rejections", ShortcutBatchImportTests.FormatsBoundedPrivacySafeRejections)
    ];
}
