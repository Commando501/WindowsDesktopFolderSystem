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
  -ReleaseUrl https://github.com/OWNER/REPOSITORY/releases/tag/v0.1.0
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

Push an annotated or lightweight tag whose name is a valid SemVer prefixed by
`v`, for example `v0.1.0`. The release workflow builds and tests the tagged
commit, produces the self-contained application and installer, generates a
SHA-256 checksum and release manifest, stages exactly those three assets, and
creates the GitHub Release. It refuses to replace an existing release, which
prevents an accidental asset overwrite. Enable GitHub's immutable releases
setting as an additional repository-side control.

The manifest records the updater behavior as `download-then-prompt`: a future
in-app updater may download the verified installer in the background, but must
ask the user before launching it. The updater must verify `sizeBytes` and
`sha256` before displaying the install prompt.

Published assets are limited to:

- `DesktopFolders-Setup-<version>.exe`
- `DesktopFolders-Setup-<version>.exe.sha256`
- `release-manifest.json`

## Code signing (deliberately fail-closed)

Unsigned builds are the current default. Do not commit a certificate, private
key, PFX, password, token, or encoded secret.

When production signing is provisioned:

1. Install the signing certificate and its private key in the release runner's
   certificate store, or insert a trusted managed-signing action immediately
   before each existing `Invoke-CodeSigning.ps1` step.
2. Add repository variable `RELEASE_SIGNING_REQUIRED` with value `true`.
3. Add `WINDOWS_SIGNING_TIMESTAMP_URL` as a repository variable containing an
   HTTPS timestamp URL.
4. Add `WINDOWS_SIGNING_CERT_THUMBPRINT` as an encrypted Actions secret. (A
   thumbprint is not a private key, but treating release configuration as a
   secret reduces unnecessary disclosure.)

Once signing is required, the workflow stops if the signing tool, certificate,
timestamp URL, or a valid post-signing signature is missing. It signs and
verifies the application binaries before packaging and the installer afterward.
The manifest is generated last, so its hash and signing metadata describe the
exact released installer.

`RELEASE_SIGNING_REQUIRED` may be unset, `false`, or `true`; any other
value stops the release. Never add signing material to the checkout or release
staging directory.

## Public repository safety checklist

- Enable secret scanning and push protection.
- Enable private vulnerability reporting and direct reports to the security
  policy rather than public issues.
- Protect `main` and `v*` tags with rulesets; require CI and reviewed changes.
- Replace the deliberately invalid owner in `.github/CODEOWNERS` with a real
  maintainer user or team, then require Code Owner review. Until that happens,
  the file documents intended coverage but cannot enforce approval.
- Keep Actions permissions read-only by default. Only the tag release job has
  `contents: write`.
- Enable immutable releases and disallow tag updates/deletion in the release
  ruleset.
- Review Dependabot pull requests before merging action SHA or NuGet updates.
