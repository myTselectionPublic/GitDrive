# Validation record

Initial implementation date: 2026-12-21. This file records actual checks, rather than planned acceptance criteria. Update the outcome table after running the supplied commands.

## Environment

- Windows x64, host-reported OS version 10.0.26300.
- Final build/test SDK: official .NET 10.0.405 in ignored `.tools/dotnet-10.0.405`, with .NET 10.0.16. SDK 10.0.100 was used for initial bootstrap; the machine initially exposed only SDK 7.0.201.
- Git 2.55.0.windows.5.
- All automated integration remotes are local, disposable bare repositories under `.tools/test-runs`. No hosting accounts are used by the automated suite. User-authorized live account diagnostics are recorded separately below.

## Current run

| Check | Outcome |
| --- | --- |
| Release build of complete solution | Passed with zero warnings and errors |
| Storage/domain/integration suite | Passed: 13/13 checks on SDK 10.0.405 / .NET 10.0.16, including account isolation and access-error regression checks |
| Self-contained Windows x64 publish | Passed: v0.2.0 at `artifacts/v0.2.0/win-x64/GitDrive.Desktop.exe`, including .NET and Windows Desktop 10.0.16 |
| Desktop render smoke check | Passed: packaged v0.2.0 launched, displayed its metadata-derived version label, loaded the embedded window/tray/sidebar artwork, rendered `artifacts/v0.2.0/ui-smoke.png` and `tray-icon.png`, and exited with code 0 without starting sync |

The first test run exposed read-only Git object attributes during disposable test-directory cleanup. Cleanup now clears file attributes only inside verified test roots before removing them. Subsequent integration checks exposed Windows `File.Move(..., overwrite: true)` failing while the destination was held against writes. A native probe and full regression suite verified `File.Replace` for existing destinations; new destinations still use non-overwriting moves.

The final passing regression run includes refusal to recreate an established missing sync folder, canonical ordering of deserialized manifests, reuse of matching remote object representations, recovery for empty object directories left after pruning and storage-layer placement of filesystem/watcher concerns. A final desktop-only pass corrected button contrast and wrapped long activity/error messages; the portable publish and UI smoke render were repeated for those UI changes.

## Automated coverage

The executable suite tests three-way merges and deterministic conflict copies; unsafe paths and manifests; actual raw 80,000,000-byte and compressed 80,000,001-byte files; gzip before split with highly compressible data; actual 50,000,000-byte compressed parts; empty files; round-trip hashes; corrupted stored bytes; declared decompression limits; preservation of an edit made during staging; and staging failure before local deletions.

Git integration checks cover empty branch initialization, two-client add/update/rename/delete, Unicode filenames, restoration of old content after pruning, an actual 80,000,001-byte file downloaded as an ordinary original file, simultaneous edit conflict copies, unavailable remotes and retry, no-op commit suppression, a real rejected concurrent push, baseline-save interruption recovery, refusal of unrelated source trees, profile identity rebinding and missing-root protection. A real filesystem watcher test verifies that creating a file causes an automatic background commit/push and can then be downloaded by another device.

Account regressions use real local repositories to verify separate private-cache `credential.username` values, changing the selected account without rebinding/resetting the baseline, clearing the selection, and reading settings saved before the username field existed. Error tests verify that GitHub repository-not-found and authentication failures explain account access, while unrelated failures retain their details and other hosts do not receive GitHub-only instructions.

The UI smoke run uses a separate test profile, suppresses the tray and places the window off screen. The captured setup window, including the account field and sign-in button, was visually inspected. This checks XAML/resource loading and packaged launch; it does not exercise clicking sign-in or tray controls.

## User-reported GitHub access repair

A user-authorized read-only `git ls-remote` reproduced “Repository not found” outside GitDrive. The user confirmed that the account with repository access differed from GCM's saved account. The selected username was applied only to the verified private cache and existing profile settings, preserving the folder/branch binding and baseline; global Git settings and unrelated accounts were left intact.

An interactive GCM browser login launched from the tool environment did not present a visible browser window. That attempt was cancelled and replaced with GCM's console device login. The device flow displayed an authorization URL and one-time code, then exited with `expired_token` before authorization completed. Hosted access remains unverified and requires a fresh user-initiated sign-in. No authorization codes or tokens are recorded in this file. No direct push was issued during diagnosis.

The running older executable was left untouched. The updated package was published separately to avoid overwriting a running Windows executable. The user must quit the old instance from its tray before opening v0.1.1 for the same profile.

## Unvalidated areas

Hosted-provider authentication and quotas; manual tray/pause/resume/folder-picker interaction; full accessibility and high-DPI testing; fresh OS installation; signed packaging; power-loss durability; disk-full fault injection; sleep/wake/logout; malicious directory replacement races; symlink/junction behavior across filesystems; long-path combinations; antivirus; platform builds outside Windows; all future virtual filesystem/mobile features.

These are release-readiness gaps, not claims that the prototype currently passes those scenarios.

## Windows icon update (v0.1.2)

- Generated `Assets/GitDrive.ico` and `GitDrive.png` from the editable SVG with `scripts/build-icons.ps1` under Windows PowerShell STA. No external image package/service was used.
- Checked the ICO header/directory for all eight required square frames: 16, 20, 24, 32, 48, 64, 128 and 256 pixels.
- Visually inspected actual-size light/dark previews at `artifacts/icons/icon-preview.png`.
- Built the full Release solution with zero warnings/errors and published to a separate directory, preserving running older executables.
- Extracted the packaged executable's native icon and compared every pixel with the corresponding source ICO frame: exact match.
- Ran the packaged UI smoke check. The tray icon was loaded and cloned from the embedded resource, rasterized successfully and disposed on exit. The window's icon and sidebar resources loaded with the same package.
- This update changes only desktop artwork/resource lifetime and version metadata. The last behavioral regression suite remains the 13/13 passing account/sync run above; it was not repeated for this visual update. Native icon/resource checks and the desktop build/publish/smoke checks were run for v0.1.2.

Manual observation of the live Windows notification area/taskbar, pinned-shortcut caching and switching DPI between monitors remains unvalidated. Restart into the new build to replace the running application's icons.

## Versioning and commit workflow (v0.2.0)

- Recorded the user's mandatory commit, summary and semantic-versioning workflow in AGENTS.md, the regeneration specification, README and CHANGELOG.md.
- Classified the pending account selection/browser sign-in additions as compatible functionality and incremented the application from its initial 0.1.0 source baseline to 0.2.0. Local previews 0.1.1 and 0.1.2 are collected in this feature release; the storage protocol remains v1.
- Changed the desktop footer to derive its version from compiled assembly informational metadata rather than a separately maintained literal.
- Built the full Release solution with zero warnings/errors and published to `artifacts/v0.2.0/win-x64`. Verified the executable's ProductVersion starts with 0.2.0.
- Ran the packaged UI/tray-resource smoke check, which exited with code 0, and visually confirmed the footer displays `Preview 0.2.0`.
- This task changes documentation/workflow, version metadata and version-label presentation. The previous 13/13 account/sync regression results remain applicable; the data/sync/authentication behavior was not changed or retested by this task.
