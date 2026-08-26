# Safe Shortcut Drop Import Design

## Status

Approved in the Codex task on 2026-08-25. This design starts the first
application-development phase after the immutable unsigned `v0.1.0` release.
Release tags, release assets, updater publication policy, and signing policy are
outside this feature.

## Goal

Let a user add safe shortcuts to the open Desktop Folders container by dropping
existing files, folders, applications, Windows shortcuts, or an HTTP/HTTPS URL
onto the folder surface.

## Scope

The phase provides capture only:

- Import one or more filesystem targets from a WPF file-drop payload.
- Import one HTTP/HTTPS URL from a WPF Unicode-text payload.
- Classify targets with the existing `ShortcutTargetPolicy` safety boundary.
- Add accepted shortcuts to the active folder in source order.
- Report rejected targets without discarding accepted targets.
- Skip an exact kind/canonical-target duplicate already in the active folder.
- Persist one validated final snapshot for each drop batch.

Moving or reordering existing library items, Start Menu scanning, search,
appearance assets, command/script shortcuts, desktop-shell integration, release
work, and schema changes are out of scope.

## User-visible behavior

The content surface of an open folder is the only drop target. A supported
payload receives the Copy cursor and a visible drop highlight. Unsupported
payloads receive the None cursor and cannot mutate the library.

Filesystem classification is deterministic:

- Existing directory: folder shortcut.
- Existing `.exe`: application shortcut; default working directory is the
  executable's parent directory.
- Existing `.lnk`: application shortcut; arguments and working directory remain
  null so launch-time resolution can use the embedded link fields.
- Other existing safe file: file shortcut.
- HTTP/HTTPS text: website shortcut.

A batch is limited to 256 inputs. Accepted inputs are added in input order.
Missing targets, unsafe file types, unsupported URI schemes, control characters,
oversized fields, duplicates, and library-capacity excesses are rejected with a
bounded reason. Mixed batches use partial success.

The existing Add Shortcut dialog remains available, so drag and drop is never
the only accessible way to create a shortcut.

## Architecture

### Storage isolation seam

Before feature tests run, `DesktopFolders.Update` gains an internal
`UpdateStorageBoundary`. Public construction remains fixed to
`%LOCALAPPDATA%\DesktopFolders`; only the friend test assembly can inject a
temporary root. This removes the current need to run the Update harness under
the live application profile while preserving the production containment rule.

### Import classification

`ShortcutImportService` is UI-independent. It consumes typed input values and
returns accepted `ShortcutDefinition` records plus per-input rejections. It may
inspect path existence and metadata, but it never opens, executes, copies,
moves, renames, edits, or deletes a target.

### WPF payload translation

`ShortcutDropDataReader` is the only component that knows WPF data formats. It
translates `IDataObject` into import inputs, prefers FileDrop when an object
contains both formats, rejects custom formats, and enforces the batch bound
before classification.

### Library mutation

`MainWindowViewModel` orchestrates import into the active folder. It enforces
library count limits, skips current-folder duplicates, assigns deterministic
initial coordinates, and coalesces collection notifications into one logical
`LibraryChanged` event. The resulting snapshot must pass `LibraryValidator`.

The WPF window contains only event translation and visual-state code. Safety,
classification, duplicate policy, and mutation rules remain testable without a
live window.

## Safety and failure handling

- No import path may invoke a process or shell.
- Existing `ShortcutTargetPolicy` remains authoritative.
- FileDrop paths must resolve to existing, fully qualified filesystem entries.
- Website input must be one absolute HTTP/HTTPS URI.
- `.lnk` files remain stored as links and are re-resolved/revalidated on launch.
- Per-input failures are data, not exceptions escaping into the dispatcher.
- Programming errors and broken invariants still fail loudly.
- Rejection summaries shown in the UI are bounded and do not log target values.

## Testing

The package-free App harness covers classification, payload translation, batch
ordering, duplicates, limits, partial success, one change notification, and
validator-clean snapshots. The Update harness proves its temporary storage root
and reruns all existing security tests. Existing Core, release, build, and
format gates remain required.

WPF event wiring and persistence across a real relaunch are accepted only in
Windows Sandbox or another disposable Windows profile. The host
`%LOCALAPPDATA%\DesktopFolders` profile must never be used.

## Acceptance

- Schema remains version 1.
- Valid batches of up to 256 inputs import deterministically.
- Unsafe inputs cannot create shortcuts.
- Mixed batches retain accepted inputs and report rejected inputs.
- Exact duplicates in the active folder are skipped.
- A batch emits one persistence notification and produces a valid snapshot.
- Original filesystem targets remain byte-for-byte and metadata unchanged.
- Manual shortcut creation, launch safety, persistence, and updating regressions
  remain green.

