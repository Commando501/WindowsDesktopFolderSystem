# Desktop Folders RC-to-GA Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:subagent-driven-development` or `superpowers:executing-plans` task-by-task.

**Goal:** Publish an unsigned `v0.1.0-rc.1`, validate it in Windows Sandbox, then promote the accepted source to `v0.1.0`.

**Architecture:** Retain the existing fail-closed release workflow but explicitly configure unsigned publication. Validate installers in an isolated Sandbox, preserve immutable release assets, and repeat qualification as `rc.2` after any shipped binary fix.

**Tech Stack:** .NET 10/WPF, PowerShell, Inno Setup 6, GitHub Actions/Releases, Windows Sandbox.

**Spec:** `docs/superpowers/plans/2026-08-23-release-qualification.md`

## Global Constraints

- Do not add Azure, managed signing, PFX, certificate, or signing-provider integration.
- Set `RELEASE_SIGNING_REQUIRED=false`; unsigned Windows warnings are expected.
- Never launch against the existing `%LOCALAPPDATA%\DesktopFolders` profile.
- Any binary fix after publishing an RC advances to the next RC and repeats qualification.
- Never replace, move, or delete an existing release tag or immutable release.

---

### Task 1: Align release documentation

**Files:**
- Modify: `installer/README.md`
- Create: `docs/release-runbook.md`
- Include: this plan file

**Interfaces:**
- Produces: the binding unsigned-release policy and executable RC-to-GA runbook consumed by Tasks 2-5.

- [ ] Branch from current `origin/main` as `codex/rc-to-ga`.
- [ ] Update `installer/README.md` to state that `RELEASE_SIGNING_REQUIRED` must explicitly be `true` or `false`; document this project's `false` policy, expected “Unknown Publisher” warnings, and SHA-256 verification.
- [ ] Add `docs/release-runbook.md` containing the Sandbox checklist, RC retry rule, three-asset contract, and GA promotion steps.
- [ ] Correct the safety checklist to reflect the solo-maintainer PR/CI ruleset instead of requiring an impossible independent Code Owner approval.
- [ ] Run release-validation tests and `git diff --check`, commit, open a PR, wait for CI, and merge normally.

### Task 2: Configure unsigned release controls

**External state:**
- Repository variable: `RELEASE_SIGNING_REQUIRED=false`
- Tag ruleset: active for `refs/tags/v*`, blocks deletion and non-fast-forward updates while allowing creation.

**Interfaces:**
- Consumes: the unsigned policy from Task 1.
- Produces: fail-closed repository configuration required before any release tag.

- [ ] Set `RELEASE_SIGNING_REQUIRED=false` with `gh variable set`.
- [ ] Create the active `v*` tag ruleset.
- [ ] Re-read both settings and confirm no Azure or Windows-signing variables/secrets exist.
- [ ] Confirm `v0.1.0-rc.1` remains unused.

### Task 3: Qualify and smoke-test the RC candidate

**Generated files only:**
- `artifacts/rc-acceptance/**`

**Interfaces:**
- Consumes: merged `origin/main` and repository controls from Tasks 1-2.
- Produces: committed-source build/test/package evidence and a passed Sandbox lifecycle record.

- [ ] Archive the merged `main` commit and run the complete clean-snapshot gate: warning-free build, App/Core/Update harnesses, release validation, formatting verification, single-file publish, Inno compilation, manifest generation, and exact three-asset staging.
- [ ] Enable Windows Sandbox from an elevated PowerShell session if disabled; reboot only when Windows reports it is required, then verify `WindowsSandbox.exe` exists.
- [ ] Generate ignored Sandbox configuration under `artifacts/rc-acceptance/`, mapping staged assets read-only and an evidence directory read/write.
- [ ] Inside Sandbox, verify the checksum before launching the installer.
- [ ] Install to the default per-user location, accept the expected unsigned warning, and launch.
- [ ] Create and rename a folder, add a Notepad shortcut, edit it, close the app, relaunch, and verify persistence.
- [ ] Run silent uninstall and verify application files are removed while user data remains.
- [ ] Reinstall and verify the preserved library loads.
- [ ] Run interactive uninstall, choose data removal, and verify both application and Sandbox user-data directories are gone.
- [ ] Record hashes and pass/fail evidence. Any failure blocks tagging.

### Task 4: Publish and verify `v0.1.0-rc.1`

**External state:**
- Annotated tag and immutable GitHub prerelease: `v0.1.0-rc.1`

**Interfaces:**
- Consumes: exact qualified `origin/main` commit and Sandbox evidence from Task 3.
- Produces: verified public RC with exactly three immutable assets.

- [ ] Create an annotated `v0.1.0-rc.1` tag on the exact qualified `origin/main` commit and push it.
- [ ] Wait for the release workflow; repair failures through a PR without moving the tag.
- [ ] Verify the prerelease contains exactly the installer, its `.sha256`, and `release-manifest.json`.
- [ ] Download all three assets and independently verify filename, size, SHA-256, checksum text, release URL, `signingRequired=false`, `signing.status=unsigned`, and expected `NotSigned` Authenticode status.
- [ ] Run an install/launch/relaunch sanity check on the downloaded installer in a fresh Sandbox.
- [ ] Use the RC personally without a formal timed soak. A binary defect produces `rc.2` and repeats Tasks 3-4.

### Task 5: Promote to `v0.1.0`

**External state:**
- Annotated tag and immutable GitHub stable release: `v0.1.0`

**Interfaces:**
- Consumes: accepted RC source and public RC assets.
- Produces: verified stable release and an exercised RC-to-stable update path.

- [ ] Confirm the accepted RC source has no unresolved personal-use blocker and all intervening changes are documentation-only; otherwise publish and accept another RC first.
- [ ] Tag that accepted source commit as annotated `v0.1.0` and wait for the stable release workflow.
- [ ] Repeat the three-asset, checksum, manifest, and unsigned-status verification.
- [ ] In a fresh Sandbox, install the accepted RC, launch it after `v0.1.0` is public, and verify the updater discovers the stable release, downloads the verified installer, prompts before launch, installs successfully, and preserves the library.
- [ ] If the post-GA upgrade check fails, fix through a PR and publish `v0.1.1`; never rewrite `v0.1.0`.

## Acceptance

- No application API, schema, or domain-model changes are planned.
- Repository interface: `RELEASE_SIGNING_REQUIRED=false`.
- Release interface: one immutable installer, one checksum, and one manifest per tag.
- Acceptance requires automated qualification, the Sandbox lifecycle matrix, published-asset verification, and the RC-to-stable updater check.
