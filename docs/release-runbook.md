# Desktop Folders release runbook

This runbook is the executable release procedure for the unsigned
RC-to-GA sequence. It assumes a clean checkout of the qualified source on
`main`, .NET 10, PowerShell, Inno Setup 6, and Windows Sandbox.

## Release policy and asset contract

- Set the repository variable `RELEASE_SIGNING_REQUIRED=false`. The release
  workflow must fail if the setting is absent or is not an explicit boolean
  value (`true` or `false`).
- Unsigned installers are expected to show an “Unknown Publisher” warning.
  Verify the installer SHA-256 before accepting that warning or launching the
  installer. Compare the downloaded file with both the `.sha256` asset and the
  `sha256` value in `release-manifest.json`.
- Every release contains exactly three assets:

  1. `DesktopFolders-Setup-<version>.exe`
  2. `DesktopFolders-Setup-<version>.exe.sha256`
  3. `release-manifest.json`

  The manifest must identify the exact installer filename, byte size, SHA-256,
  release URL, `signingRequired=false`, and `signing.status=unsigned`.

## RC qualification and Sandbox checklist

For `v0.1.0-rc.1` (or the next RC after a retry), qualify the exact source
commit before tagging:

1. Run the build, App/Core/Update harnesses, release-validation harness,
   formatting verification, single-file publish, Inno compilation, manifest
   generation, and exact three-asset staging. Record command output and hashes
   beneath `artifacts/rc-acceptance/`.
2. Use a fresh Windows Sandbox session and map the staged assets read-only;
   map a separate evidence directory read/write. Do not use the host
   `%LOCALAPPDATA%\DesktopFolders` profile.
3. In Sandbox, verify the staged installer checksum before launching it.
4. Install to the default per-user location, accept the expected unsigned
   warning, and launch the application.
5. Create and rename a folder, add a Notepad shortcut, edit the shortcut, close
   the app, relaunch, and verify the folder and shortcut persist.
6. Run silent uninstall. Verify application files are removed while the user
   library and application data remain.
7. Reinstall and verify the preserved library loads.
8. Run interactive uninstall, choose data removal, and verify both application
   files and the Sandbox user-data directory are gone.
9. Record pass/fail evidence, installer and manifest hashes, and the exact
   qualified commit. A failed or incomplete check blocks tagging.

## RC retry rule

Once an RC is published, never move or replace its tag or immutable assets. If
any shipped binary needs a fix, make the focused change through the normal PR
and CI path, then qualify and publish the next RC (`rc.2`, `rc.3`, and so on)
from the new commit. Repeat the full qualification and Sandbox checklist for
that RC; do not promote a prior RC after a binary fix.

Documentation-only changes that do not alter the shipped binary may remain on
the accepted source, subject to the normal PR and CI rules. Any uncertainty
about whether a change can affect the binary is treated as a new RC.

## GA promotion

After personal acceptance of the RC, confirm there is no unresolved
personal-use blocker and that the accepted source is the exact source to
promote. Tag that commit as annotated `v0.1.0` and wait for the stable release
workflow. Verify the stable release has exactly the three contract assets and
independently re-check filename, size, checksum text, manifest URL and hash,
`signingRequired=false`, `signing.status=unsigned`, and expected `NotSigned`
Authenticode status.

In a fresh Sandbox, install the accepted RC, launch it after `v0.1.0` is
public, and verify that the updater discovers the stable release, downloads
the verified installer, prompts before launch, installs successfully, and
preserves the library. If the post-GA upgrade check fails, fix it through a PR
and publish `v0.1.1`; never rewrite `v0.1.0`.

## PR and CI safety gate

Use a pull request for every source change and wait for all required CI checks
to pass before merging. This is a solo-maintainer repository, so the
maintainer may perform the review and merge after CI is green; an independent
Code Owner approval is not required. Do not push directly to `main`, rewrite
release tags, or merge with pending or failing checks.
