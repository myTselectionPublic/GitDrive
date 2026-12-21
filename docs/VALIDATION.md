# Validation record

Initial implementation date: 2026-12-21. This file records actual checks, rather than planned acceptance criteria. Update the outcome table after running the supplied commands.

## Environment

- Windows x64, host-reported OS version 10.0.26300.
- Final build/test SDK: official .NET 10.0.405 in ignored `.tools/dotnet-10.0.405`, with .NET 10.0.16. SDK 10.0.100 was used for initial bootstrap; the machine initially exposed only SDK 7.0.201.
- Git 2.55.0.windows.5.
- All integration remotes are local, disposable bare repositories under `.tools/test-runs`. No GitHub/GitLab repository or credentials were used.

## Current run

| Check | Outcome |
| --- | --- |
| Release build of complete solution | Passed with zero warnings and errors |
| Storage/domain/integration suite | Passed: 11/11 checks on SDK 10.0.405 / .NET 10.0.16 |
| Self-contained Windows x64 publish | Passed: `artifacts/win-x64/GitDrive.Desktop.exe`, including .NET and Windows Desktop 10.0.16 |
| Desktop render smoke check | Passed: packaged executable launched, rendered `artifacts/ui-smoke.png`, and exited with code 0 without starting sync |

The first test run exposed read-only Git object attributes during disposable test-directory cleanup. Cleanup now clears file attributes only inside verified test roots before removing them. Subsequent integration checks exposed Windows `File.Move(..., overwrite: true)` failing while the destination was held against writes. A native probe and full regression suite verified `File.Replace` for existing destinations; new destinations still use non-overwriting moves.

The final passing regression run includes refusal to recreate an established missing sync folder, canonical ordering of deserialized manifests, reuse of matching remote object representations, recovery for empty object directories left after pruning and storage-layer placement of filesystem/watcher concerns. A final desktop-only pass corrected button contrast and wrapped long activity/error messages; the portable publish and UI smoke render were repeated for those UI changes.

## Automated coverage

The executable suite tests three-way merges and deterministic conflict copies; unsafe paths and manifests; actual raw 80,000,000-byte and compressed 80,000,001-byte files; gzip before split with highly compressible data; actual 50,000,000-byte compressed parts; empty files; round-trip hashes; corrupted stored bytes; declared decompression limits; preservation of an edit made during staging; and staging failure before local deletions.

Git integration checks cover empty branch initialization, two-client add/update/rename/delete, Unicode filenames, restoration of old content after pruning, an actual 80,000,001-byte file downloaded as an ordinary original file, simultaneous edit conflict copies, unavailable remotes and retry, no-op commit suppression, a real rejected concurrent push, baseline-save interruption recovery, refusal of unrelated source trees, profile identity rebinding and missing-root protection. A real filesystem watcher test verifies that creating a file causes an automatic background commit/push and can then be downloaded by another device.

The UI smoke run uses a separate test profile, suppresses the tray and places the window off screen. The captured initial setup window was visually inspected. This checks XAML/resource loading and packaged launch; it does not exercise interactive authentication or tray controls.

## Unvalidated areas

Hosted-provider authentication and quotas; manual tray/pause/resume/folder-picker interaction; full accessibility and high-DPI testing; fresh OS installation; signed packaging; power-loss durability; disk-full fault injection; sleep/wake/logout; malicious directory replacement races; symlink/junction behavior across filesystems; long-path combinations; antivirus; platform builds outside Windows; all future virtual filesystem/mobile features.

These are release-readiness gaps, not claims that the prototype currently passes those scenarios.
