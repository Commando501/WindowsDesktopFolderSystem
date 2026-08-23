# Desktop Companion Integration Implementation Plan

> **Status (superseded):** This historical integration plan is superseded for release qualification by [the 2026-08-23 release qualification plan](2026-08-23-release-qualification.md). Its task checkboxes are preserved as historical record.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:test-driven-development for behavior changes. Work in the existing checkout, respect the ownership table below, and do not commit.

**Goal:** Finish the interrupted domain/UI integration, add safe persisted editing and updating, and produce a validated .NET 10 Windows release pipeline.

**Architecture:** Keep the normalized library and validation in `DesktopFolders.Core`, presentation and dialogs in `DesktopFolders.App`, and GitHub release/update policy in a UI-independent `DesktopFolders.Update` library. App startup coordinates load/create/recovery, maps the domain graph into view models, and saves debounced snapshots through the existing atomic JSON store.

**Tech Stack:** C# 14, .NET 10 LTS, WPF, package-free console test harnesses, Inno Setup 6, GitHub Actions.

## Global Constraints

- Never move or delete shortcut targets; never invoke `cmd.exe` or PowerShell; never request elevation automatically.
- Launch `.lnk` files as links, permit only HTTP/HTTPS websites, and keep arbitrary command shortcuts disabled.
- Store user data and update state under LocalAppData; fail loudly when neither primary nor backup configuration can be loaded.
- Keep GitHub `OWNER/REPOSITORY` unconfigured until supplied; disabled update UI must make that state visible.
- Allow only HTTPS GitHub API/download hosts; enforce timeouts, redirects, response/download limits, CreateNew downloads, size and SHA-256 checks, and remembered anti-downgrade state.
- Treat release digests as integrity metadata, not publisher authenticity. Prompt before closing and launching the exact verified installer.
- Build self-contained `win-x64`; per-user installer, selectable directory, optional startup only by explicit selection, and preserved LocalAppData by default.
- No telemetry, secrets, signing material, undocumented WorkerW integration, commits, repository initialization, or publishing.

## Ownership and Tasks

### Task 1: Core configuration boundaries

**Owner:** Core subagent only.

**Files:** `src/DesktopFolders.Core/**`, `tests/DesktopFolders.Core.Tests/**` (except final integration edits by primary).

- [ ] Add failing tests for maximum JSON bytes, entity/item counts, bounded strings, bounded finite coordinates, valid colors, safe target fields, and asset paths confined to a caller-supplied managed asset root.
- [ ] Implement constants and validation/read limits with clear issues/exceptions; preserve atomic save/backup/recovery behavior.
- [ ] Target .NET 10 and run the core harness.

### Task 2: Safe updater library

**Owner:** Updater subagent only.

**Files:** create `src/DesktopFolders.Update/**` and `tests/DesktopFolders.Update.Tests/**`; do not edit the WPF app or release scripts.

- [ ] Write failing package-free tests for semantic version ordering, manifest/schema rejection, host allowlisting, draft/prerelease filtering, hash/size rejection, malformed responses, redirect/timeout limits, CreateNew downloads, and highest-version/release-ID downgrade rejection.
- [ ] Implement explicit configuration, GitHub release/manifest parsing, bounded HTTP/download flow, verified-installer result, persisted update acceptance state, and safe stale-file cleanup.
- [ ] Target .NET 10 and run the updater harness.

### Task 3: Release and repository hardening

**Owner:** Release subagent only.

**Files:** `.github/**`, `installer/**`, `scripts/**`, `.gitignore`, root `SECURITY.md`; do not edit `src/**` or `tests/**`.

- [ ] Upgrade workflows/docs/scripts to .NET 10, tighten least privilege/action pins/staging, generate installer plus SHA-256 manifest assets, and retain fail-closed future signing hooks.
- [ ] Validate per-user Inno behavior, selectable directory, explicit startup task, uninstall/config preservation defaults, and single installer output.
- [ ] Harden ignores and add root security policy, Dependabot, and CODEOWNERS coverage without inventing maintainers or repository coordinates.

### Task 4: WPF integration and persisted editing

**Owner:** Primary agent only.

**Files:** `src/DesktopFolders.App/**` plus application-focused tests if needed.

- [ ] Reconcile constructor/enumeration mappings; load or create LocalAppData library at startup; surface unrecoverable load failures without overwriting data.
- [ ] Map domain to presentation and snapshots back to domain; debounce saves for folder/shortcut additions, layout, coordinates, and styles.
- [ ] Add safe shortcut selection/creation and use the launcher with separate target, arguments, and working directory values.
- [ ] Integrate updater status/check/download/prompt flow while keeping unconfigured builds visibly disabled.

### Task 5: Primary integration, review, and validation

**Owner:** Primary agent only.

- [ ] Review every subagent diff for scope, correctness, overlap, security, and missing requirements; fix integration defects with focused regression tests.
- [ ] Run Release builds and both harnesses, formatting verification, self-contained `win-x64` publish, static release/security review, Inno compilation when available, and a no-shortcut smoke launch.
- [ ] Report exact successes, failures, changed files, and remaining GitHub/signing placeholders. Do not commit.
