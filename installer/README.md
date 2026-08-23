# Installer and release pipeline

Desktop Folders is published as a self-contained Windows x64 application, then
packaged as a single Inno Setup executable. The installer defaults to a per-user
location (`%LOCALAPPDATA%\Programs\DesktopFolders`) and leaves the destination
page enabled so the user can choose another writable location.

## Local packaging

Prerequisites:

- .NET 10 SDK
- Inno Setup 6 (`ISCC.exe` on `PATH`, or installed in its standard location)

From the repository root:

```powershell
./scripts/Publish-App.ps1 -Version 0.1.0
./scripts/Package-Installer.ps1 -Version 0.1.0
./scripts/New-ReleaseManifest.ps1 `
  -Version 0.1.0 `
  -InstallerPath ./artifacts/installer/DesktopFolders-Setup-0.1.0.exe `
  -ReleaseUrl https://github.com/Commando501/WindowsDesktopFolderSystem/releases/tag/v0.1.0
```

Generated output belongs under `artifacts/` and must not be committed. The root
`.gitignore` should exclude this directory.

The installer requests `PrivilegesRequired=lowest`, targets a per-user
directory, keeps the directory page enabled, and creates Start Menu launch and
uninstall entries. Desktop and startup shortcuts are unchecked tasks: neither
is created unless the user selects it explicitly.

Application data lives under `%LOCALAPPDATA%\DesktopFolders`, independently
of the install directory. Updates preserve that directory. Interactive
uninstall defaults to keeping the library, managed assets, and update state;
the user can explicitly choose to remove the whole directory. Silent uninstall
always preserves user data.

## Publishing a release

Push an annotated tag whose name is a valid SemVer prefixed by
`v`, for example `v0.1.0`. The release workflow builds and tests the tagged
commit, produces the self-contained application and installer, generates a
SHA-256 checksum and release manifest, stages exactly those three assets, and
creates the GitHub Release. It refuses to replace an existing release, which
prevents an accidental asset overwrite. Enable GitHub's immutable releases
setting as an additional repository-side control.

The implemented in-app updater uses the manifest's `download-then-prompt`
behavior: it may download the verified installer in the background, but asks
the user before launching it. The updater verifies `sizeBytes` and `sha256`
before displaying the install prompt.

Published assets are limited to:

- `DesktopFolders-Setup-<version>.exe`
- `DesktopFolders-Setup-<version>.exe.sha256`
- `release-manifest.json`

Run the package-free release checks before tagging:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
  -File ./scripts/tests/ReleaseValidation.Tests.ps1
```

The checks exercise SemVer channel classification, exact single-file publish
contents, release staging and checksum behavior, manifest tamper rejection, and
required-signing failure. They do not install prerequisites or publish a
release. `Package-Installer.ps1` also refuses to compile if the publish
directory contains anything other than the non-empty root
`DesktopFolders.exe`, matching the installer's recursive `[Files]` input.

## Code signing (deliberately fail-closed)

Unsigned builds are the current default. Do not commit a certificate, private
key, PFX, password, token, or encoded secret.

Certificate, PFX, managed-signing, and signing-provider integration are outside
this unsigned release sequence. The existing fail-closed signing hooks remain
available for a separately approved future release policy.

`RELEASE_SIGNING_REQUIRED` must be explicitly set to `true` or `false`; any
other value, including an unset variable, stops the release. This project uses
`RELEASE_SIGNING_REQUIRED=false` for its current releases. Unsigned Windows
installers are expected to show an “Unknown Publisher” warning; accept that
warning only after independently verifying the installer’s SHA-256 value
against its `.sha256` asset and the release manifest. Never add signing
material to the checkout or release staging directory.

## Public repository safety checklist

- Enable secret scanning and push protection.
- Enable private vulnerability reporting and direct reports to the security
  policy rather than public issues.
- Protect `main` and `v*` tags with rulesets; require pull requests and passing
  CI before merging. This is a solo-maintainer repository: the maintainer may
  review and merge their own pull request after the required CI checks pass;
  do not require an independent Code Owner approval that cannot be provided.
- Keep the configured `@Commando501` CODEOWNERS entries as ownership metadata,
  without treating them as an additional independent approval gate.
- Keep Actions permissions read-only by default. Only the tag release job has
  `contents: write`.
- Enable immutable releases and disallow tag updates/deletion in the release
  ruleset.
- Review Dependabot pull requests before merging action SHA or NuGet updates.
