# Desktop Folders

Desktop Folders is a local-first Windows desktop companion for organizing
nested folders of shortcuts without moving or deleting the shortcut targets.
The WPF application supports grid and free-form layouts, editable folder and
shortcut metadata, atomic JSON persistence with backup recovery, and an
integrity-checked in-app updater.

## Shortcut capture

Open a Desktop Folders folder and drop any of these onto its content surface:

- existing files or directories;
- `.exe` applications;
- Windows `.lnk` files; or
- one absolute `http://` or `https://` address as text.

File drops take precedence when Windows supplies both files and text. A drop is
limited to 256 inputs, preserves input order, and uses partial success: valid
targets are added while invalid, unsafe, missing, duplicate, or over-capacity
items are skipped with a bounded summary. Exact target duplicates in the open
folder are not added again.

Import only creates shortcut definitions and placements. It never opens,
executes, copies, moves, renames, edits, or deletes the dropped target. Script
and command targets, prohibited Windows shells, relative paths, missing paths,
and non-HTTP(S) URLs are rejected by the same target policy used elsewhere in
the application. `.lnk` files remain links and are resolved and revalidated at
launch time.

The manual **＋ Shortcut** action remains available for keyboard-driven and
explicit shortcut creation.

## Local data and updates

Application state is stored independently of the installation directory under
`%LOCALAPPDATA%\DesktopFolders`:

- `library.json` and `library.json.bak` contain the library and recovery copy;
- `assets\` is the managed asset boundary;
- `updates\` contains downloaded update artifacts; and
- `diagnostics\` contains bounded, privacy-safe local event logs.

The updater checks the configured GitHub repository, downloads an installer,
verifies its manifest-declared size and SHA-256, and asks before launching that
exact verified path. Releases are intentionally unsigned, so this integrity
check does not establish publisher identity.

## Build and test

The repository requires the .NET 10 SDK and Windows for the WPF project.

```powershell
dotnet build ./src/DesktopFolders.App/DesktopFolders.App.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.App.Tests/DesktopFolders.App.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Core.Tests/DesktopFolders.Core.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Update.Tests/DesktopFolders.Update.Tests.csproj --configuration Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/tests/ReleaseValidation.Tests.ps1
dotnet format ./src/DesktopFolders.App/DesktopFolders.App.csproj --verify-no-changes --no-restore --verbosity minimal
```

The package-free harnesses create unique temporary roots and must not use the
existing `%LOCALAPPDATA%\DesktopFolders` profile. Run manual application,
installer, updater, and relaunch acceptance tests in Windows Sandbox or another
disposable Windows profile.

Release packaging and updater details are in
[`installer/README.md`](installer/README.md). The immutable v0.1.0 release
process is recorded in [`docs/release-runbook.md`](docs/release-runbook.md);
application development after that release does not rewrite its tag or assets.
