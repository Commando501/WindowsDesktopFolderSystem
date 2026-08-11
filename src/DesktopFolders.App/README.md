# DesktopFolders.App

Presentation-only WPF vertical slice for the desktop folder companion. It intentionally uses in-memory sample view models and does not define persistence or a competing domain model.

## Run

```powershell
dotnet run --project src/DesktopFolders.App/DesktopFolders.App.csproj
```

The ordinary borderless window is positioned near the right edge of the primary work area. Open folders from the left rail, navigate nested folders with breadcrumbs, switch layout modes, toggle **Edit layout** to drag free-form handles, and use the add/style actions to exercise the prototype state.

## Integration seam

`MainWindowViewModel` is the temporary presentation adapter. Replace its `SeedSamples` data and command bodies with mappings/calls into `DesktopFolders.Core`; keep domain persistence out of this project.
