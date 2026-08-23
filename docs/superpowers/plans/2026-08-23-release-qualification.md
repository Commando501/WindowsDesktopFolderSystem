# Desktop Folders Release Qualification Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn the current feature-complete working tree into a reproducible, repository-configured, CI-qualified first release candidate.

**Architecture:** Preserve the current Core/App/Update boundaries and consolidate the existing integration work without redesigning it. Repository-specific configuration belongs in the updater defaults and GitHub ownership files; release behavior remains enforced by package-free harnesses, fail-closed scripts, CI, and the tag-triggered release workflow.

**Tech Stack:** C# 14, .NET 10 LTS, WPF, PowerShell, Inno Setup 6, GitHub Actions, GitHub CLI.

**Spec:** `docs/superpowers/plans/2026-08-12-desktop-companion-integration.md`, plus the user-approved release sequence recorded in the Codex task on 2026-08-23.

## Global Constraints

- Never move or delete shortcut targets; never invoke `cmd.exe` or PowerShell from shortcut launch behavior; never request elevation automatically.
- Store application data and updater state under `%LOCALAPPDATA%\DesktopFolders`; release qualification must not overwrite an existing user library.
- Updates must use `Commando501/WindowsDesktopFolderSystem`, HTTPS GitHub hosts, bounded downloads, size and SHA-256 verification, explicit installer confirmation, and remembered anti-downgrade state.
- Build self-contained `win-x64`; the publish directory must contain exactly one non-empty root `DesktopFolders.exe`.
- The installer remains per-user, directory-selectable, and preserves LocalAppData by default.
- Never commit secrets, private keys, certificates containing private keys, passwords, tokens, or encoded credentials.
- Authenticode signing remains fail-closed when required. Do not publish an unsigned prerelease without an explicit user ruling at the release gate.
- Work on `codex/release-qualification`; do not push directly to `main`.

---

### Task 1: Consolidate and configure the integration work

**Files:**
- Create: `docs/superpowers/plans/2026-08-23-release-qualification.md`
- Modify: `.github/CODEOWNERS`
- Modify: `.github/workflows/ci.yml`
- Modify: `.github/workflows/release.yml`
- Modify: `docs/superpowers/plans/2026-08-12-desktop-companion-integration.md`
- Modify: `installer/README.md`
- Modify: `scripts/Package-Installer.ps1`
- Create: `scripts/Resolve-ReleaseVersion.ps1`
- Create: `scripts/Test-PublishContents.ps1`
- Create: `scripts/tests/ReleaseValidation.Tests.ps1`
- Modify: `src/DesktopFolders.App/ViewModels/DesktopItemViewModel.cs`
- Modify: `src/DesktopFolders.App/Views/ShortcutCreationDialog.xaml`
- Create: `src/DesktopFolders.App/Views/LibraryItemEditingDialog.xaml`
- Create: `src/DesktopFolders.App/Views/LibraryItemEditingDialog.xaml.cs`
- Modify: `src/DesktopFolders.Update/UpdateClient.cs`
- Modify: `src/DesktopFolders.Update/UpdateContracts.cs`
- Modify: `tests/DesktopFolders.Update.Tests/Harness.cs`

**Interfaces:**
- Consumes: `MainWindowViewModel` editing calls and `ApplicationUpdateCoordinator` acceptance calls already committed on `main`.
- Produces: configured `UpdateRepositoryConfiguration.BuildDefault`, a complete library-item editing surface, accepted-installer high-water-state persistence, strict release validation scripts, and CI coverage for those scripts.

- [ ] **Step 1: Add a failing updater configuration test**

Add a package-free harness case named `build default targets production repository` to `tests/DesktopFolders.Update.Tests/Harness.cs`. Assert that `UpdateRepositoryConfiguration.BuildDefault.Owner` is `Commando501`, `Repository` is `WindowsDesktopFolderSystem`, and `IsConfigured` is true.

- [ ] **Step 2: Run the updater harness and verify the new test fails**

Run:

```powershell
dotnet run --project ./tests/DesktopFolders.Update.Tests/DesktopFolders.Update.Tests.csproj --configuration Release
```

Expected: the new configuration test fails because `BuildDefault` still contains `OWNER/REPOSITORY`.

- [ ] **Step 3: Configure production repository coordinates**

Change `UpdateRepositoryConfiguration.BuildDefault` in `src/DesktopFolders.Update/UpdateContracts.cs` to:

```csharp
public static UpdateRepositoryConfiguration BuildDefault { get; } =
    new("Commando501", "WindowsDesktopFolderSystem");
```

Keep the placeholder rejection in `IsConfigured` so tests and downstream callers can still represent an unconfigured repository explicitly.

- [ ] **Step 4: Complete repository ownership and documentation**

Replace every `@REPLACE_WITH_REAL_MAINTAINER` entry in `.github/CODEOWNERS` with `@Commando501`. Update `installer/README.md` so the local manifest example uses `https://github.com/Commando501/WindowsDesktopFolderSystem/releases/tag/v0.1.0`, and describe the updater as implemented rather than future work. Add a superseded/status note at the top of `docs/superpowers/plans/2026-08-12-desktop-companion-integration.md` that points to this qualification plan; do not rewrite its historical task checkboxes.

- [ ] **Step 5: Run release behavior tests in CI**

Add a `Validate release behavior` PowerShell step in `.github/workflows/ci.yml` after the C# harnesses and before publishing:

```yaml
      - name: Validate release behavior
        shell: pwsh
        run: powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/tests/ReleaseValidation.Tests.ps1
```

- [ ] **Step 6: Review the complete integration diff**

Inspect every modified and untracked file listed above. Confirm the app references are now present in Git, the accepted-installer state advances only after re-verifying the exact pending file, package validation rejects sidecars, release-channel classification follows SemVer prerelease rules, and no secret or signing material is present.

- [ ] **Step 7: Run focused validation**

Run:

```powershell
dotnet build ./src/DesktopFolders.App/DesktopFolders.App.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.App.Tests/DesktopFolders.App.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Core.Tests/DesktopFolders.Core.Tests.csproj --configuration Release
dotnet run --project ./tests/DesktopFolders.Update.Tests/DesktopFolders.Update.Tests.csproj --configuration Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./scripts/tests/ReleaseValidation.Tests.ps1
dotnet format ./src/DesktopFolders.App/DesktopFolders.App.csproj --verify-no-changes --no-restore --verbosity minimal
git diff --check
```

Expected: build succeeds with zero errors; all four harness groups pass; formatting and `git diff --check` exit zero.

- [ ] **Step 8: Commit the consolidated work**

Stage only the files named by this task and commit:

```powershell
git commit -m "chore: qualify the first desktop folders release"
```

---

### Task 2: Prove clean-checkout and installer reproducibility

**Files:**
- Verify: committed tree from Task 1
- Generate only: `artifacts/release-qualification/**`

**Interfaces:**
- Consumes: the committed application, updater, scripts, workflows, and installer definition from Task 1.
- Produces: clean-snapshot build/test evidence, a single-file published app, and a compiled installer when Inno Setup 6 is available.

- [ ] **Step 1: Verify a clean committed snapshot**

Archive `HEAD` to `artifacts/release-qualification/source.zip`, expand it beneath `artifacts/release-qualification/source`, and run the Task 1 build, all C# harnesses, release behavior harness, and format verification against the expanded snapshot.

Expected: the snapshot requires no untracked working-tree files and all commands exit zero.

- [ ] **Step 2: Publish the release-candidate application**

Run:

```powershell
./scripts/Publish-App.ps1 -Version 0.1.0-rc.1 -OutputDirectory ./artifacts/release-qualification/publish/win-x64
./scripts/Test-PublishContents.ps1 -PublishDirectory ./artifacts/release-qualification/publish/win-x64
```

Expected: exactly one non-empty `DesktopFolders.exe` exists at the publish root.

- [ ] **Step 3: Compile the installer**

Use Inno Setup 6 `ISCC.exe` and run:

```powershell
./scripts/Package-Installer.ps1 -Version 0.1.0-rc.1 `
  -PublishDirectory ./artifacts/release-qualification/publish/win-x64 `
  -OutputDirectory ./artifacts/release-qualification/installer
```

Expected: exactly one `DesktopFolders-Setup-0.1.0-rc.1.exe` is produced. If Inno Setup is absent, request approval to install it through a trusted package source before continuing.

- [ ] **Step 4: Generate and stage release assets**

Generate `release-manifest.json` for `https://github.com/Commando501/WindowsDesktopFolderSystem/releases/tag/v0.1.0-rc.1`, then stage the installer, checksum, and manifest with `Stage-ReleaseAssets.ps1`.

Expected: the stage contains exactly those three files and the manifest hash/size match the installer.

- [ ] **Step 5: Perform safe smoke checks**

Do not launch the application against an existing `%LOCALAPPDATA%\DesktopFolders` library. Run a GUI/install smoke only in an isolated Windows user/session or equivalent disposable environment. If none is available, record that manual smoke remains a release-gate blocker rather than risking user data.

---

### Task 3: Qualify through GitHub and publish the prerelease

**Files:**
- Remote branch: `codex/release-qualification`
- Pull request target: `main`
- Prerelease tag: `v0.1.0-rc.1`

**Interfaces:**
- Consumes: the green committed branch and release artifacts from Tasks 1-2.
- Produces: a reviewed CI-green merge on `main`, followed by a GitHub prerelease with the three immutable release assets.

- [ ] **Step 1: Reconcile with the remote**

Run `git fetch origin --prune --tags`, confirm `v0.1.0-rc.1` does not exist, and reconcile any remote `main` changes without force-pushing.

- [ ] **Step 2: Push the qualification branch and create a pull request**

Push `codex/release-qualification`, create a PR targeting `main`, and include the build/test/publish/installer evidence and any remaining manual-smoke limitation.

- [ ] **Step 3: Observe and repair CI**

Wait for every required check. If a check fails, reproduce it locally, fix it with a focused regression test where behavior changed, commit, push, and wait again. Do not merge with failing or pending checks.

- [ ] **Step 4: Merge the qualified pull request**

Merge without force-pushing, then verify the remote `main` commit equals the PR merge result and its checks remain green.

- [ ] **Step 5: Resolve the signing release gate**

If trusted signing is not provisioned, stop before tagging and obtain an explicit user ruling on whether `v0.1.0-rc.1` may be published unsigned. Never silently downgrade a required signing configuration.

- [ ] **Step 6: Tag and verify the prerelease**

Create annotated tag `v0.1.0-rc.1` on the qualified `main` commit, push the tag, wait for the release workflow, and verify the GitHub prerelease contains exactly:

- `DesktopFolders-Setup-0.1.0-rc.1.exe`
- `DesktopFolders-Setup-0.1.0-rc.1.exe.sha256`
- `release-manifest.json`

Download the manifest and checksum metadata and confirm they describe the published installer before reporting completion.
