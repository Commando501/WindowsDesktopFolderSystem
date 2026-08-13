# DesktopFolders.App

WPF desktop companion for the Desktop Folders domain model. The app loads and atomically saves its per-user library under the DesktopFolders LocalAppData directory, creates safe shortcut definitions, and keeps update checks disabled until GitHub repository coordinates are configured.

## Run

```powershell
dotnet run --project src/DesktopFolders.App/DesktopFolders.App.csproj
```

The ordinary borderless window is positioned near the right edge of the primary work area. Open folders from the left rail, navigate nested folders with breadcrumbs, switch layout modes, toggle **Edit layout** to drag free-form handles, and use the add/style actions to edit the persisted library.

## Data and update boundaries

The presentation layer maps `DesktopFolders.Core` documents into view models and creates validated snapshots for the debounced persistence coordinator. Shortcut targets are never moved or deleted. The app accepts only the exact installer path returned by `DesktopFolders.Update`, then asks the user before launching it.
