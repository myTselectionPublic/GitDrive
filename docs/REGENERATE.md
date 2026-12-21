# Regeneration specification and requirements ledger

This is the durable instruction set for recreating GitDrive from scratch. It records the product request, the implementation interpretation and acceptance criteria. It is not a transcript of internal agent instructions. Update it whenever product scope or behavior changes.

## Original product request

> I want to make a Windows application which works similar to GoogleDrive/Dropbox and allows to store files in cloud. Yet the storage behind it should be based on a git repo (eg github, gitlab, etc). Whenever files are added/updated/removed within the GitDrive folder, these should be automatically get committed and pushed into the git repo. Whenever files are larger then 80MB, these should (transparantly) get compressed and split in archives of max 50MB, yet the end user shouldn't see this when listing the files in the mounted GitDrive. Later on, versions of such app for android,iphone,linux,max could be added too, for now let's focus on Windows x64 at start. Define a clean architecture, make sure to track all instructions in an MD file to allow to re-generate the full app later on if a new AI model would become availble.

Interpret `max` as macOS. Initial architecture and prototype decisions below are implementation assumptions, rather than additional user approvals.

## Requirements and delivery status

| ID | Requirement | Current implementation / status |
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
| R11 | Fix existing GitHub repository reported as missing when a different account is saved | Optional per-profile Git username, explicit GCM browser sign-in and actionable repository-access errors; existing profile identity and baseline are preserved |
| R12 | Use a nice, consistent Windows taskbar and tray icon | Custom cloud-and-Git vector mark, eight-size embedded Windows ICO, matching sidebar PNG, and a reproducible native asset generator |
| R13 | After every change, commit to Git, summarize changes, and increment the version according to impact | Commit each completed change set with validation, update CHANGELOG.md, report the version/commit/summary, and use PATCH for fixes, MINOR for compatible functionality, MAJOR for breaking changes |
| R14 | Keep most files readable in Git and use unique names only for large-file fragments so files remain usable without the app | Protocol v2 stores ordinary files at original paths and numbered gzip fragments under `.gitdrive`; each snapshot includes standalone recovery instructions and PowerShell |
| R15 | No need to foresee backwards compatibility | Support only protocol v2; do not add legacy readers/writers or migration tooling. Unknown/old formats must fail explicitly without touching visible files |
| R16 | Empty repository still fails; add re-initialization | Recognize absent branches and existing empty Git trees before loading an obsolete baseline. Bootstrap from complete local files. Add an explicit action to archive owned cache/baseline/staging under the profile lease, preserving settings, binding and originals, then resume normal sync |
| R17 | Remove previous versions while keeping current files | User selected only the configured GitDrive storage branch. Prepare a reconciled snapshot, show the target/counts and require its exact branch name. Push a single parentless commit with an explicit expected-head lease; reject concurrent local/remote edits, retain other branches/tags and disclose retained copies/provider limitations |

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

Expose one profile per application data directory. Settings contain a remote URL, branch, absolute visible local folder, polling interval (30–3600 seconds, default 60), and optional `gitUsername`. Older settings without `gitUsername` load with the default credential selection. Default branch is `gitdrive`; default local folder is `%USERPROFILE%\GitDrive`; default state path is `%LOCALAPPDATA%\GitDrive`. Lock folder/remote/branch identity after first connection. Authentication account selection is editable without rebinding or resetting the baseline. Add a process mutex and file lease per profile. Reject overlapping visible/cache paths, network shares and linked paths. Support `--data-dir`, `--background`, `--no-start` and an isolated UI render smoke command.

The UI must allow connecting, folder selection, opening the folder, pause/resume and sync requests. Show status, last success, file/conflict counts and recent activity. Closing the window keeps syncing in the tray; tray Quit cancels and disposes the worker. Auto-resume a saved configuration at application launch. Use structured error messages and avoid token/password entry.

Use the custom cloud-and-Git mark consistently in the executable, WPF window/taskbar, Windows notification area and sidebar. The canonical editable asset is `src/GitDrive.Desktop/Assets/GitDrive.svg`: a 64 by 64 vector with a rounded blue gradient tile, white cloud and bold blue three-node Git branch. Commit its generated ICO/PNG runtime assets. Regenerate them with `powershell.exe -NoProfile -STA -File scripts/build-icons.ps1`, which uses built-in WPF vector rendering and supports the master's rect/path/circle/linear-gradient primitives, without fonts or third-party packages. Preserve alpha transparency and ICO sizes 16, 20, 24, 32, 48, 64, 128 and 256. Set the project `ApplicationIcon`, embed ICO/PNG as WPF resources, set `Window.Icon`, and load a cloned native tray icon at `SystemInformation.SmallIconSize` from the embedded ICO. Keep the native icon alive until after NotifyIcon disposal, then dispose it. Do not fall back to `SystemIcons.Application`. The sidebar uses the matching PNG. Icon verification should cover packaged PE extraction, resource loading, small-size light/dark previews and the normal UI smoke render. The smoke render exports the actual loaded tray icon beside its window image.

Preserve complete original files in the visible folder. In the backing branch, files up to and including 80,000,000 bytes must be ordinary files at their original paths, without extra raw hashed copies. Above that size, gzip-compress the original and split the output into fragments at most 50,000,000 bytes, named `.gitdrive/archives/<original-sha256>/content.gitdrive.gz.000001` with six-digit one-based indices. Never load the whole file into memory. Use standard-library SHA-256, verify stored parts/originals, bound decompression to declared length and install verified temporary files only.

Protocol v2 reserves only the top-level `.gitdrive` namespace. Put its manifest at `.gitdrive/manifest.json` and include `.gitdrive/RECOVERY.md` and `.gitdrive/restore.ps1` in every published snapshot. The standalone script must run using Windows PowerShell 5.1/standard .NET without GitDrive or .NET 10, export normal files and gzip archives to a separate empty folder, reject unsafe paths/links/collisions/corrupt parts, enforce size/hash checks and never overwrite output. Also document standard `cat | gzip -dc` recovery.

Recompute raw-file metadata from actual tracked Git files on fetch so ordinary Git adds/edits/deletes up to 80 MB work. Preserve user `.gitignore`, `.gitattributes`, root `manifest.json` and `objects/` files as ordinary data. Disable filters/newline conversion through `.git/info/attributes`, disable submodule recursion, and force-stage the managed tree so ignore rules cannot omit files. Freeze required payloads into a private verified cache outside the checkout before pruning/copying paths. Raw files retain their paths; only large files use content-addressed published fragments. Keep the 80 MB threshold and 50 MB fragment cap unchanged.

The user explicitly rejected the need for backwards compatibility. Support only protocol v2; do not build legacy readers/writers or migration commands. Nonempty old-format branches remain rejected. Old/corrupt baselines block established current-format branches until explicit local re-initialization. An absent branch or genuinely empty Git tree has no managed deletion history, so current local files bootstrap it without reading the obsolete baseline. A valid zero-file manifest still propagates deletions. Application 1.0.0 introduced the breaking persistent contract; 1.1.0 adds compatible maintenance controls without changing protocol v2. Both remain Windows previews.

A successful sync pass must:

1. Fetch the selected remote branch into an ownership-checked private repository; accept only the GitDrive tree shape and regular files. Recognize an absent branch or an existing empty Git tree as uninitialized.
2. Load and validate the last successfully applied baseline for an initialized remote. For an uninitialized remote, use an empty comparison baseline so stale state cannot imply deleting current local files. This is a runtime decision, never an accepted manifest JSON flag.
3. Scan/hash all visible files. Treat a missing root, unreadable file, link, locked file or ambiguous path as a failed scan, never as deletion.
4. Compare baseline/local/remote per path. Adopt one-sided changes and identical changes. When both sides edit a file differently, retain the remote content at its original name and the local content in a deterministic conflict copy. Edits survive simultaneous deletes.
5. Validate the entire planned namespace before mutating files or publishing. Resolve ordinary renames as delete plus add; reject unresolved case/file-directory collisions.
6. Capture changed local content while denying writes on Windows. Reuse matching representations and freeze required payloads outside the checkout. Materialize ordinary files, archive fragments and metadata, prune obsolete private checkout files, force-stage, commit only when changed and push without force.
7. If the push loses a race, fetch and re-plan against the same baseline, at most three times in a pass. Authentication/network/quota failures leave local content intact and retry later.
8. Stage and verify all incoming content, then rescan to reject edits made while downloading. Recheck each target under a Windows handle denying writes before deletion/replacement; never overwrite a newly created untracked target.
9. Save the new baseline atomically only after publication and materialization both succeed. An interruption leaves the old baseline for reconciliation on restart. Do not equate push failure with successful sync.

Use filesystem events as wakeups, plus periodic complete scans to handle watcher overflows or missed events. Debounce for two seconds, bound automatic sync frequency with a ten-second cooldown, and back off errors up to five minutes. Prevent overlapping sync passes. Cancellation must stop Git subprocess trees and dispose handles. Offline local edits persist as ordinary files; standalone offline commits are not required in v0.1.

Use Git Credential Manager or an existing SSH agent. Disable interactive terminal/GCM credential prompts, repository hooks, automatic signing, automatic GC, external protocol helpers and attributes/filters affecting stored bytes. Pass arguments using `ProcessStartInfo.ArgumentList`, without a shell. Use fixed author `GitDrive <gitdrive@localhost>` and deterministic commit messages containing a file count. Git operations have two-minute timeouts. Never put secrets into configuration URLs.

Apply `gitUsername` with `git config --local credential.username` only in the ownership-checked private cache; clearing the field unsets that local preference. Never change global Git settings, log out unrelated accounts or confuse commit authorship with login identity. Add a **Sign in to GitHub…** action for HTTPS on github.com: validate the entered username, pause the worker, call `git credential-manager github login --username <account> --browser --force` using structured arguments, allow interaction only for that explicit action, and keep tokens with GCM. Discard authentication subprocess output rather than logging it. Bound sign-in to five minutes and cancel its process tree on application exit. Resume automatically only if syncing was running when the explicit sign-in action began. A successful sign-in is not proof of repository access; the subsequent sync/read-only check verifies access. Explain GitHub's ambiguous “Repository not found” response and remediation instead of assuming the repository is absent.

Implement explicit repository maintenance separately from normal sync. Re-initialize must pause/dispose the worker, acquire the exclusive profile lease, validate immutable profile/cache ownership and containment/reparse safety, and archive repository, owner marker, baseline and staging into a unique maintenance-backups folder. Roll back completed moves on failure; never delete visible files or run Git in their folder. Preserve settings/binding and restart normal sync after success. No legacy format is parsed during this reset.

For Remove branch history, pause normal sync and hold the profile lease through preview/confirmation/application. Fetch, scan, reconcile and freeze the current desired snapshot using ordinary conflict rules; create a parentless commit without moving the remote. Show remote/branch, logical file/conflict counts, previous reachable commit count and the prepared commit. Exact ordinal branch-name confirmation is mandatory. Store the proposal privately under an opaque preview ID, re-scan local fingerprints, then push only that branch with `--force-with-lease=refs/heads/<branch>:<observed-head>` (empty expected head for an absent branch). Consume a confirmed attempt once; a failed lease/protection check requires a new review. Never automatically retry a force operation. Only after accepted publication apply guarded local files and save the baseline. Preserve other branches/tags. Do not promise permanent deletion, remote garbage collection or immediate quota reduction; forks, clones, host caches and local maintenance backups may retain old data. Explain that subsequent edits create history again, and coordinate/reconnect other clients.

Do not implement custom cryptography, encryption, automatic history rewriting, custom OAuth/token collection, virtual files, Explorer integration, startup installation, signing, an installer or mobile clients as if they were complete. GitHub browser sign-in delegates to installed GCM; other providers/SSH retain their existing credential tools. Explain these boundaries in the README. Preserve a clear extension path.

## Acceptance tests

- Test absent remote branches and existing empty-tree commits with stale/unsupported baselines: preserve and upload current local files. A valid zero-file manifest must still propagate intentional deletion.
- Test re-initialization lease/ownership checks, rollback after a failed archive move, preservation of originals/settings/binding, unchanged remote immediately after reset and successful subsequent sync.
- Test reviewed history reset with unsynced files/conflicts, one root commit, preservation of other branches/tags and no-op reconnects from two clients. Remote races, local edits, wrong confirmation, reused previews and protected-branch rejection must not cause an unintended rewrite. Use disposable local remotes, never the live user repository.
- Extend the packaged UI smoke check to render repository tools/history confirmation and assert that only the exact branch text enables confirmation, without invoking maintenance or network operations.

- Build the entire solution with zero warnings and errors, and publish a runnable self-contained Windows x64 preview.
- Test actual files of 80,000,000 and 80,000,001 bytes. The former stays raw; the latter becomes gzip parts of at most 50,000,000 bytes. Use incompressible bytes so splitting is exercised, plus compressible content and an empty file.
- Round-trip all content and reject corrupt parts, incorrect lengths and decompression beyond declared size.
- With two local bare-repository clients, test initial empty sync, add/edit/rename/delete, Unicode names, no-op passes, simultaneous edits, and offline recovery.
- Force a real non-fast-forward push rejection and show that independent changes survive the retry.
- Simulate baseline-save interruption after materialization and show that recovery does not duplicate conflict copies.
- Test an edit during incoming staging and a corrupt incoming object: preserve local data and leave baseline unchanged.
- Reject unsafe Windows paths, traversal, case collisions, file/directory collisions, unsupported manifests, unmanaged remote trees and profile rebinding.
- Render the desktop shell in a smoke run; record which UI behaviors still need manual testing.
- Test per-cache account isolation, changing/clearing account selection without resetting the baseline, loading old settings and accurate GitHub access-error remediation. Keep browser authorization out of the automated local integration suite.
- Test ordinary clones exposing original paths, normal Git add/edit/delete changes returning to GitDrive, user ignore/filter files not suppressing/changing managed bytes, and standalone Windows PowerShell recovery of a multi-fragment large file. Reject corrupt fragments, nonempty/overlapping export destinations, traversal, reserved metadata names and old storage versions.

## Maintenance rule

When a future model completes a change set, record the request and its status here, document format changes in STORAGE_FORMAT.md and reasoning in DECISIONS.md, and update actual checks in VALIDATION.md. Keep the roadmap explicit. Do not promote planned or locally simulated behaviors to claims of hosted-provider or production validation. Backwards compatibility/migration tooling is only required if the user requests it.

Increment `Directory.Build.props` for each completed change set: PATCH for backwards-compatible bug fixes, visual refinements, documentation and maintenance; MINOR for new backwards-compatible functionality; MAJOR for any backwards-incompatible change, including during 0.x development. Use the highest level in a mixed batch and reset lower components. A large compatible feature is still MINOR; breaking a contract is MAJOR regardless of diff size. Application and storage-protocol versions are independent; increment the protocol version when its contract changes.

The desktop version label must be derived from assembly informational metadata, preserving prerelease labels and omitting build-commit metadata from the user-facing label. Keep a versioned `CHANGELOG.md` entry summarizing behavior, fixes, rationale and actual checks. Run appropriate validation, stage only authorized changes and create a local Git commit for each completed coherent task. Preserve unrelated user edits, and do not automatically push source commits. Finish with the resulting application version, commit identifier and concise summary. Read-only responses without file changes do not create an empty commit or version bump. Never embed a commit's own identifier into its contents; Git supplies the identifier after the commit is created.
