# Regeneration specification and requirements ledger

This is the durable instruction set for recreating GitDrive from scratch. It records the product request, the implementation interpretation and acceptance criteria. It is not a transcript of internal agent instructions. Update it whenever product scope or behavior changes.

## Original product request

> I want to make a Windows application which works similar to GoogleDrive/Dropbox and allows to store files in cloud. Yet the storage behind it should be based on a git repo (eg github, gitlab, etc). Whenever files are added/updated/removed within the GitDrive folder, these should be automatically get committed and pushed into the git repo. Whenever files are larger then 80MB, these should (transparantly) get compressed and split in archives of max 50MB, yet the end user shouldn't see this when listing the files in the mounted GitDrive. Later on, versions of such app for android,iphone,linux,max could be added too, for now let's focus on Windows x64 at start. Define a clean architecture, make sure to track all instructions in an MD file to allow to re-generate the full app later on if a new AI model would become availble.

Interpret `max` as macOS. Initial architecture and prototype decisions below are implementation assumptions, rather than additional user approvals.

## Requirements and delivery status

| ID | Requirement | v0.1 implementation / status |
| --- | --- | --- |
| R01 | Windows x64 application first | .NET 10 WPF application and portable publish script |
| R02 | Cloud storage backed by Git repositories | Git CLI over HTTPS or SSH; provider-independent dedicated branch |
| R03 | Automatically commit/push additions, edits and removals | Watcher-triggered, batched complete scans and periodic reconciliation |
| R04 | Files strictly larger than 80 MB compressed/split | Streaming gzip, 80,000,000-byte strict threshold; compressed parts capped at 50,000,000 bytes |
| R05 | Users see original names/files, not parts | Complete local folder, separate owned repository cache, manifest mapping |
| R06 | Dropbox/Drive-like cross-device synchronization | Downloads, deletion propagation, offline retry and three-way conflict preservation |
| R07 | Mounted GitDrive presentation | Partly delivered: ordinary materialized Explorer folder. A virtual mount and files on demand are explicit future work |
| R08 | Future Android/iPhone/Linux/macOS editions | Portable libraries and interfaces now; platform clients are roadmap work |
| R09 | Clean architecture | Separate Core, Application, Infrastructure and Desktop projects |
| R10 | Track instructions for future model regeneration | This specification plus protocol, architecture, decisions, roadmap and validation records |

## Rebuild prompt

Implement a Windows x64 Git-backed folder sync application named GitDrive using .NET 10, WPF and native Git. Retain the GNU GPL v3 license. Use SDK 10.0.405 or a later serviced .NET 10 SDK (initial portable runtime 10.0.16); update servicing versions and run the complete suite when rebuilding for distribution. Build four production projects and an executable integration suite:

```text
src/GitDrive.Core            # domain models, path policy, pure three-way merge
src/GitDrive.Application     # ports, orchestration, status/result models
src/GitDrive.Infrastructure  # native Git, files, gzip/chunks, JSON state/settings, watcher/worker
src/GitDrive.Desktop         # WPF setup/status/activity and system tray
tests/GitDrive.Tests         # isolated local Git integration and boundary tests
scripts                     # build/test/publish PowerShell entry points
docs                        # complete regeneration, protocol and decision record
```

Use the dependencies and semantics in ARCHITECTURE.md and STORAGE_FORMAT.md. Do not replace Git with a generic object-storage service or silently introduce Git LFS. A dedicated GitDrive storage branch may share a repository with other branches; refuse to use an existing unrelated source tree as the storage branch.

Expose one profile per application data directory. Settings contain a remote URL, branch, absolute visible local folder and polling interval (30–3600 seconds, default 60). Default branch is `gitdrive`; default local folder is `%USERPROFILE%\GitDrive`; default state path is `%LOCALAPPDATA%\GitDrive`. Lock folder/remote/branch identity after first connection. Add a process mutex and file lease per profile. Reject overlapping visible/cache paths, network shares and linked paths. Support `--data-dir`, `--background`, `--no-start` and an isolated UI render smoke command.

The UI must allow connecting, folder selection, opening the folder, pause/resume and sync requests. Show status, last success, file/conflict counts and recent activity. Closing the window keeps syncing in the tray; tray Quit cancels and disposes the worker. Auto-resume a saved configuration at application launch. Use structured error messages and avoid token/password entry.

Preserve complete original files in the visible folder. Use streaming SHA-256 from the established .NET library for integrity/content identity. Up to 80,000,000 bytes remains raw. Above that size, compress the entire original into one gzip stream and split its output into pieces of at most 50,000,000 bytes; never load the whole file into memory. Restore in numeric part order, verify each stored hash/length, bound decompression to declared length, verify the restored original, then rename it into place. Store objects and the canonical JSON manifest only in the private Git checkout.

A successful sync pass must:

1. Load and validate the last successfully applied baseline.
2. Fetch the selected remote branch into an ownership-checked private repository; accept only the GitDrive tree shape and regular files. Handle an unborn remote branch.
3. Scan/hash all visible files. Treat a missing root, unreadable file, link, locked file or ambiguous path as a failed scan, never as deletion.
4. Compare baseline/local/remote per path. Adopt one-sided changes and identical changes. When both sides edit a file differently, retain the remote content at its original name and the local content in a deterministic conflict copy. Edits survive simultaneous deletes.
5. Validate the entire planned namespace before mutating files or publishing. Resolve ordinary renames as delete plus add; reject unresolved case/file-directory collisions.
6. Capture changed local content while denying writes on Windows. Reuse matching remote content objects. Write the new manifest, remove unreferenced objects from the latest checkout, stage, commit only when changed and push without force.
7. If the push loses a race, fetch and re-plan against the same baseline, at most three times in a pass. Authentication/network/quota failures leave local content intact and retry later.
8. Stage and verify all incoming content, then rescan to reject edits made while downloading. Recheck each target under a Windows handle denying writes before deletion/replacement; never overwrite a newly created untracked target.
9. Save the new baseline atomically only after publication and materialization both succeed. An interruption leaves the old baseline for reconciliation on restart. Do not equate push failure with successful sync.

Use filesystem events as wakeups, plus periodic complete scans to handle watcher overflows or missed events. Debounce for two seconds, bound automatic sync frequency with a ten-second cooldown, and back off errors up to five minutes. Prevent overlapping sync passes. Cancellation must stop Git subprocess trees and dispose handles. Offline local edits persist as ordinary files; standalone offline commits are not required in v0.1.

Use Git Credential Manager or an existing SSH agent. Disable interactive terminal/GCM credential prompts, repository hooks, automatic signing, automatic GC, external protocol helpers and attributes/filters affecting stored bytes. Pass arguments using `ProcessStartInfo.ArgumentList`, without a shell. Use fixed author `GitDrive <gitdrive@localhost>` and deterministic commit messages containing a file count. Git operations have two-minute timeouts. Never put secrets into configuration URLs.

Do not implement custom cryptography, encryption, garbage collection/history rewriting, provider-specific login, virtual files, Explorer integration, startup installation, signing, an installer or mobile clients as if they were complete. Explain these boundaries in the README. Preserve a clear extension path.

## Acceptance tests

- Build the entire solution with zero warnings and errors, and publish a runnable self-contained Windows x64 preview.
- Test actual files of 80,000,000 and 80,000,001 bytes. The former stays raw; the latter becomes gzip parts of at most 50,000,000 bytes. Use incompressible bytes so splitting is exercised, plus compressible content and an empty file.
- Round-trip all content and reject corrupt parts, incorrect lengths and decompression beyond declared size.
- With two local bare-repository clients, test initial empty sync, add/edit/rename/delete, Unicode names, no-op passes, simultaneous edits, and offline recovery.
- Force a real non-fast-forward push rejection and show that independent changes survive the retry.
- Simulate baseline-save interruption after materialization and show that recovery does not duplicate conflict copies.
- Test an edit during incoming staging and a corrupt incoming object: preserve local data and leave baseline unchanged.
- Reject unsafe Windows paths, traversal, case collisions, file/directory collisions, unsupported manifests, unmanaged remote trees and profile rebinding.
- Render the desktop shell in a smoke run; record which UI behaviors still need manual testing.

## Maintenance rule

When a future model adds a feature, record the request and its status here, add any format migration to STORAGE_FORMAT.md, document reasoning in DECISIONS.md, and update actual checks in VALIDATION.md. Keep the roadmap explicit. Do not promote planned or locally simulated behaviors to claims of hosted-provider or production validation.
