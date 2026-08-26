# Safe Shortcut Drop Import Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use
> `superpowers:test-driven-development` for every behavior change and
> `superpowers:verification-before-completion` before each completion claim.
> Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add bounded, safe drag-and-drop shortcut capture to the active Desktop
Folders container without changing schema v1 or touching original targets.

**Architecture:** Keep import classification in a UI-independent App service,
translate WPF data formats in a small adapter, and let `MainWindowViewModel`
coordinate one validated batch mutation. First add an internal storage-boundary
seam so the Update harness can run entirely beneath `%TEMP%` while public
updater construction remains locked to `%LOCALAPPDATA%\DesktopFolders`.

**Tech Stack:** C# 14, .NET 10, WPF, package-free console harnesses, PowerShell.

**Spec:** `docs/superpowers/specs/2026-08-25-safe-shortcut-drop-import-design.md`

## Global Constraints

- Never access or modify the host `%LOCALAPPDATA%\DesktopFolders` profile.
- Never move, copy, rename, edit, delete, or execute a dropped target.
- Command and script shortcuts remain disabled.
- Keep public updater storage confined to `%LOCALAPPDATA%\DesktopFolders`.
- Keep `LibrarySchema.CurrentVersion` equal to `1`.
- Accept at most 256 inputs per drop.
- Use partial success and skip exact duplicates in the active folder.
- Do not change release tags, releases, updater publication, or signing policy.

---

### Task 1: Isolate updater test storage

**Files:**
- Create: `src/DesktopFolders.Update/UpdateStorageBoundary.cs`
- Modify: `src/DesktopFolders.Update/UpdateClient.cs`
- Modify: `src/DesktopFolders.Update/DesktopFolders.Update.csproj`
- Modify: `tests/DesktopFolders.Update.Tests/Harness.cs`

**Interfaces:**
- Produces: `internal UpdateStorageBoundary(string productRoot)` with
  `EnsureContained(string candidatePath)`.
- Produces: an internal `UpdateClient` constructor accepting that boundary.
- Preserves: all existing public constructors and `CreateForLocalAppData`.

- [x] Add a harness case that constructs the real client with a unique `%TEMP%`
  product root, downloads there, and proves a sibling path is rejected.
- [x] Change the harness helper to reference the not-yet-existing internal
  constructor and run `dotnet build` to verify RED through the missing API.
- [x] Add `InternalsVisibleTo` for `DesktopFolders.Update.Tests`.
- [x] Implement `UpdateStorageBoundary` and route download containment through
  the production or injected boundary.
- [x] Replace the harness `Temp` helper with one harness-owned root beneath
  `%TEMP%\DesktopFolders.Update.Tests\<guid>` and clean it in `finally`.
- [x] Run the Update harness and verify all existing plus new cases pass without
  touching `%LOCALAPPDATA%\DesktopFolders`.
- [x] Commit as `test: isolate updater storage from the user profile`.

### Task 2: Classify safe shortcut import inputs

**Files:**
- Create: `src/DesktopFolders.App/Services/ShortcutImportModels.cs`
- Create: `src/DesktopFolders.App/Services/IShortcutImportService.cs`
- Create: `src/DesktopFolders.App/Services/ShortcutImportService.cs`
- Create: `tests/DesktopFolders.App.Tests/ShortcutImportTests.cs`
- Modify: `tests/DesktopFolders.App.Tests/TestCatalog.cs`

**Interfaces:**
- Produces: `ShortcutImportInputKind`, `ShortcutImportInput`,
  `ShortcutImportRejection`, and `ShortcutImportBatch`.
- Produces: `IShortcutImportService.Import(IReadOnlyList<ShortcutImportInput>)`.

- [x] Add literal, behavior-focused tests for directory, `.exe`, `.lnk`, safe
  file, and HTTP/HTTPS classification.
- [x] Add rejection tests for missing paths, scripts, commands, unsafe file
  extensions, non-HTTP URI schemes, control characters, oversized fields, and
  more than 256 inputs.
- [x] Run the App harness and verify RED because the import API is absent.
- [x] Implement minimal classification through `ShortcutTargetPolicy`.
- [x] Ensure `.exe` receives its parent working directory while `.lnk` receives
  null arguments and working directory.
- [x] Run the App harness and verify GREEN.
- [x] Commit as `feat: classify safe dropped shortcut targets`.

### Task 3: Translate bounded WPF drop payloads

**Files:**
- Create: `src/DesktopFolders.App/Services/ShortcutDropDataReader.cs`
- Create: `tests/DesktopFolders.App.Tests/ShortcutDropDataReaderTests.cs`
- Modify: `tests/DesktopFolders.App.Tests/TestCatalog.cs`

**Interfaces:**
- Produces:
  `ShortcutDropDataReader.TryRead(IDataObject, out IReadOnlyList<ShortcutImportInput>)`.

- [x] Add tests using real WPF `DataObject` instances for FileDrop, Unicode-text
  HTTP/HTTPS, mixed formats, unsupported text, custom formats, empty data, and
  the 256-item bound.
- [x] Run the App harness and verify RED because the reader is absent.
- [x] Implement the smallest adapter: prefer FileDrop, otherwise accept one
  HTTP/HTTPS text value, otherwise return false.
- [x] Run the App harness and verify GREEN.
- [x] Commit as `feat: read bounded shortcut drop payloads`.

### Task 4: Add one validated batch to the active folder

**Files:**
- Modify: `src/DesktopFolders.App/ViewModels/MainWindowViewModel.cs`
- Modify: `src/DesktopFolders.App/App.xaml.cs`
- Modify: `tests/DesktopFolders.App.Tests/LibraryEditingTests.cs`
- Modify: App test helpers constructing `MainWindowViewModel`

**Interfaces:**
- Produces: `ShortcutImportSummary(int AddedCount,
  IReadOnlyList<ShortcutImportRejection> Rejections)`.
- Produces:
  `MainWindowViewModel.ImportShortcuts(IReadOnlyList<ShortcutImportInput>)`.

- [x] Add tests for no active folder, active-folder placement, stable order,
  mixed success, duplicate skipping, shortcut/placement limits, deterministic
  coordinates, one `LibraryChanged` event, and a validator-clean snapshot.
- [x] Run the App harness and verify RED because batch import is absent.
- [x] Inject `IShortcutImportService` through the view-model constructor.
- [x] Implement capacity and canonical duplicate checks before adding each
  accepted definition.
- [x] Add batch-notification coalescing so one drop publishes one final change.
- [x] Run the App and Core harnesses and verify GREEN.
- [x] Commit as `feat: add shortcut batches to the active folder`.

### Task 5: Wire the folder drop surface

**Files:**
- Modify: `src/DesktopFolders.App/MainWindow.xaml`
- Modify: `src/DesktopFolders.App/MainWindow.xaml.cs`

**Interfaces:**
- Consumes: `ShortcutDropDataReader.TryRead` and
  `MainWindowViewModel.ImportShortcuts`.

- [x] Add `AllowDrop` and drag/drop event bindings only to the open-folder
  content surface.
- [x] Add a visual Copy-target highlight and update the empty-state copy.
- [x] Implement code-behind that sets Copy/None effects, resets visual state,
  invokes batch import, and displays a bounded rejection summary.
- [x] Build immediately and fix only compile/binding errors introduced here.
- [x] Run the complete App harness.
- [x] Commit as `feat: import shortcuts by dropping them into a folder`.

### Task 6: Document and verify the phase

**Files:**
- Create: `README.md`
- Modify: `src/DesktopFolders.App/README.md`
- Update: this plan's checkboxes as tasks complete

- [x] Document product scope, supported drop types, safety behavior, data paths,
  isolated tests, and build commands in the root README.
- [x] Correct the App README's updater and monitor-positioning descriptions and
  add drag/drop usage.
- [x] Run build, App/Core/Update harnesses, release validation, formatting, and
  `git diff --check` from the feature branch.
- [x] Inspect `git status` and confirm only planned tracked files changed.
- [x] In Windows Sandbox, exercise valid, invalid, mixed, duplicate, relaunch,
  and target-preservation cases. If Sandbox is unavailable, report this exact
  unverified acceptance item rather than launching against the host profile.
- [x] Perform a focused review against `origin/main` and resolve all Critical or
  Important findings. The review found and fixed silent oversized-tail
  truncation in `90e6241`.
- [x] Commit documentation/verification adjustments as
  `docs: describe safe shortcut drop import`.

Windows Sandbox acceptance completed on 2026-08-25. Persisted evidence recorded
262 added shortcuts: one safe file, one mixed-batch safe file, one website,
three folder/application/link inputs, and the first 256 oversized-batch files.
The duplicate, script, FTP URL, and oversized tail were absent; target hashes
and timestamps were unchanged and the relaunched library remained schema v1.
The host application profile was not used.

## Final acceptance commands

```powershell
dotnet build ./src/DesktopFolders.App/DesktopFolders.App.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.App.Tests/DesktopFolders.App.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Core.Tests/DesktopFolders.Core.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Update.Tests/DesktopFolders.Update.Tests.csproj --configuration Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/tests/ReleaseValidation.Tests.ps1
dotnet format ./src/DesktopFolders.App/DesktopFolders.App.csproj --verify-no-changes --no-restore --verbosity minimal
git diff --check
```
