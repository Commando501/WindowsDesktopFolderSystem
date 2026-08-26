# DesktopFolders.App

WPF desktop companion for the Desktop Folders domain model. The app loads and
atomically saves its per-user library under `%LOCALAPPDATA%\DesktopFolders`,
creates safe shortcut definitions, and checks the configured Desktop Folders
GitHub repository for updates.

## Run

```powershell
dotnet run --project src/DesktopFolders.App/DesktopFolders.App.csproj
```

The borderless window is positioned near the upper-right of the work area on
the monitor containing the pointer, with per-monitor DPI conversion. Open
folders from the left rail, navigate nested folders with breadcrumbs, switch
layout modes, toggle **Edit layout** to drag free-form handles, and use the
add/style actions to edit the persisted library.

Drop existing files, directories, `.exe` applications, or `.lnk` files onto an
open folder to add shortcuts. A single HTTP/HTTPS address supplied as text is
also accepted. File drops take precedence over text, batches are capped at 256,
duplicates in the open folder are skipped, and valid inputs remain accepted
when other inputs are rejected. The drop path only captures definitions; it
does not open or modify any target.

## Data and update boundaries

The presentation layer maps `DesktopFolders.Core` documents into view models
and creates validated snapshots for the debounced persistence coordinator.
Shortcut targets are never moved or deleted. Local state includes
`library.json`, its `.bak` recovery copy, managed assets, bounded diagnostics,
and downloaded updates under `%LOCALAPPDATA%\DesktopFolders`.

The app accepts only the exact installer path returned by
`DesktopFolders.Update`, after manifest size and SHA-256 verification, then asks
the user before launching it. Current releases are intentionally unsigned, so
the integrity check does not prove publisher identity.
