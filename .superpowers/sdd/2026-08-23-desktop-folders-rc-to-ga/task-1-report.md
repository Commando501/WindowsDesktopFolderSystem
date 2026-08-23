# Task 1 report: Align release documentation

## Implementation summary

- Updated `installer/README.md` with the explicit `RELEASE_SIGNING_REQUIRED`
  validation policy: only `true` or `false` are accepted, this project uses
  `false`, unsigned releases may show an “Unknown Publisher” warning, and the
  installer SHA-256 must be checked against the checksum asset and manifest.
- Added `docs/release-runbook.md` with the unsigned three-asset contract,
  Windows Sandbox qualification checklist, RC retry rule, GA promotion steps,
  and solo-maintainer PR/CI safety gate.
- Included the supplied RC-to-GA plan file in the commit as required.

## Tests and commands

`powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/tests/ReleaseValidation.Tests.ps1`

Output: passed all 9 release-validation checks, including SemVer channel
classification, publish-content validation, exact three-asset staging,
manifest tamper rejection, and fail-closed signing configuration.

`git diff --check`

Output: exit code 0; no whitespace errors.

## Files changed

- `installer/README.md`
- `docs/release-runbook.md`
- `docs/superpowers/plans/2026-08-23-desktop-folders-rc-to-ga.md`

## Self-review findings

- Documentation consistently requires the literal `true`/`false` signing
  setting and states the repository’s unsigned `false` policy.
- The runbook names exactly the three release assets and requires independent
  SHA-256, manifest, and unsigned-status verification.
- Sandbox steps avoid the host user library and cover install, persistence,
  silent uninstall, reinstall, and data-removing interactive uninstall.
- RC binary fixes advance to a new immutable RC; GA promotion and post-GA
  fallback preserve immutable tags.
- The safety checklist and runbook reflect the solo-maintainer PR/CI ruleset
  without requiring an impossible independent Code Owner approval.

## Concerns

- Windows Sandbox and GUI lifecycle checks were not run because this task is
  documentation-only; the runbook identifies them as release-gate work for the
  qualification task.
- No PR, CI wait, merge, tag, push, GitHub settings change, or external release
  action was performed; those actions remain with the controller.

## Commit

`2225098 docs: align desktop folders release runbook`
