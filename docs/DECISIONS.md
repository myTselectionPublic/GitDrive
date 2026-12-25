# Implementation decisions

## 2.0.0 · Portable catalogs only

Removing the standalone launch option is a breaking application change. Reject old shortcuts before acquiring the profile mutex or opening the catalog. Keep existing data on disk. Profile transfers use the versioned export in Options → Portability. Keep the existing portable catalog version and storage protocol v2.

## 1.23.0 · Bounded scans and archive policy

Stream directory enumeration into Parallel.ForEachAsync with bounded per-profile concurrency. Keep path validation and before/after checks. Accept a metadata hit only for baseline and remote agreement on a clean path. Force full scans at startup, on manual requests, after errors or overflow and at the configured interval. Invalidate both sides of file renames. Directory renames still trigger full scans.

Freeze each unique payload before modifying the private checkout. Reuse an existing checkout part only after checking its actual length and hash. A same-directory rename can move the owned file before pruning. Keep the final Git tree check. Compression settings affect new captures only. Store already-compressed media as gzip with stored deflate blocks. No new decoder, credentials or runtime dependency is needed.

## 1.22.0 · Provider and branch review

Provider APIs belong to Infrastructure. Use the existing profile CLI or GCM, restrict returned clone URLs to the selected HTTPS origin, recheck identity and namespace before creation and verify the response. Persist only the latest service name for browser preferences. Credentials remain computer-specific. List heads separately from an isolated shallow inspection. Require explicit trust for bare folders, validate separation and recheck availability before Git transport. No automatic server initialization or change to v2.

## 1.21.0 · Reviewed portable replacement

A relocation probe showed bundled Git returning success while skipping a deep path. Enable core.longpaths per private Git invocation without touching user or machine configuration. Retain the exact staged path check.

Use GitHub release asset names constrained to the current edition. Verify size and SHA-256 with a bounded download, restrict redirects to GitHub release storage and ask Windows PowerShell for Authenticode status. Digest agreement with the release API detects corruption. It does not independently establish a trusted publisher. Reject invalid signatures and require explicit consent even for signed builds. There is no pinned signing identity or background execution of downloads.

Allow only application roots from the standalone archive. Stage within GitDriveData, check source overlap, stop all profiles and swap on the same volume. Maintain a rollback stack, an interruption marker and a checksum of the previous program files. Manual recovery may be necessary if Windows locks the executable, power is lost or rollback itself fails. Keep installer replacement with the PortableApps installer after the user exits GitDrive. Only location hints, inventories and verified downloads are added to the existing portable layouts. No new system installation is required.

## 1.20.0 · File safety

Only defer Windows sharing or lock violations for previously tracked files unchanged on the branch. A deferred failure is surfaced after saving the safe upload result, so automatic workers retry and a final pass cannot report success. Avoid path suppression for deletes, incoming changes and mirror modes. The full journal recovery scan verifies distinct compressed payloads from the checkout. Preserve the original spelling of Unicode names and guard against aliasing. Compare the private index tree with the expected path set and rebuild a mismatched private index once. Only unchanged case-only renames avoid counting as bulk deletion.

## 1.19.0 · Shared controls and privacy

Use one modeless dashboard per catalog and keep the individual windows and Options host. Save catalog preferences atomically under the same portable data root as the catalog. An unreadable preference file starts the group on hold. Each worker checks a shared pause deadline independently of its own pause and other policy gates. Manual update checks only read the public release endpoint. No updater, service or additional runtime dependency is installed.

Keep file names in memory for the current session. Persist typed events, counts, elapsed seconds and logical bytes. Use the same typed fields for filtered exports. Require confirmation for copying the current error. Read the Windows color preference when following Windows and save overrides in the portable file.

Initial decisions recorded 2026-12-21. These are engineering choices for the first implementation and can be revisited with explicit compatibility and test updates.

| ID | Choice | Reason and consequence |
| --- | --- | --- |
| ADR-001 | .NET 10, WPF, x64 Windows shell | Native folder picker/tray and a portable BCL-based engine, with minimal dependencies. WPF remains a Windows adapter; do not try to port its widgets to mobile. See [Microsoft WPF migration guidance](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/migration). |
| ADR-002 | Ordinary folder in v0.1 | Delivers transparent original-file listing without writing a kernel driver. Uses full local disk space. Files on demand and a virtual mount remain unfinished scope. |
| ADR-003 | Private checkout separate from visible files | Hides archive representation without hidden files in the user's folder and confines destructive Git operations to app-owned state. Costs another current-content copy plus Git history. |
| ADR-004 | Native Git CLI | Reuses HTTPS/SSH and established credential helpers across GitHub/GitLab/self-hosted providers. Requires Git to be installed; background auth must be configured first. |
| ADR-005 | Dedicated managed branch, default `gitdrive` | Prevents treating arbitrary application source as a sync manifest. Allows another branch in an existing repository, but one dedicated private repository is easier to operate. |
| ADR-006 | Decimal MB, strict `> 80,000,000` | Makes thresholds explicit. A raw 80 MB file is intentionally larger than the archive part cap; cap applies only after the large-file threshold. |
| ADR-007 | Gzip first, fixed-size compressed parts second | Gzip is standard and streamable, requires no archive library and respects the cap even for incompressible files. Parts must be concatenated for extraction; updates can rewrite most of a large compressed object. |
| ADR-008 | Manifest plus content-addressed objects | Separates logical names from representation and deduplicates identical contents. Manifest paths remain plaintext. Uses standard SHA-256 solely for identity/integrity. |
| ADR-009 | Three-way snapshot reconciliation | Cross-device edits and deletes need a common local baseline. Text merging is inappropriate for arbitrary binaries; preserve whole-file conflict copies. |
| ADR-010 | Remote content at original path in edit/edit conflicts | Produces a consistent shared name while preserving local bytes in a deterministic copy. Edit/delete conflicts preserve the edited file. No conflict-resolution UI yet. |
| ADR-011 | Push before materialize; baseline saved last | A rejected push cannot change the visible folder. Interrupted local application remains retryable against the previous baseline. Multi-file application is not atomic. |
| ADR-012 | Refetch/reconcile after rejected push | Handles optimistic concurrency without force pushing, rebasing binary trees or committing text conflict markers into a manifest. Limit three attempts per cycle. |
| ADR-013 | Watcher hints plus complete hash scans | Missed events, rename batches and timestamp preservation must not hide edits. Correctness first, with a known performance cost on large collections. |
| ADR-014 | No Git LFS | The requested backend is the repository itself, including split archives. LFS stores payloads separately and would change that contract. |
| ADR-015 | No automatic history pruning | Pruning could erase other clients' history and requires coordinated policy. Deletions shrink the latest tree but retain historical storage. |
| ADR-016 | Locked profile identity | Reusing an old deletion baseline for a new folder or repository can destroy data. New folder/repo/branch requires a new `--data-dir`. |
| ADR-017 | Self-contained Windows portable publish | Makes evaluation possible without installing .NET; Git is still a prerequisite. Signing and an installer are roadmap items. |
| ADR-018 | Executable tests without third-party packages | Keeps the prototype reproducible with SDK/Git alone and exercises real Git processes. Run the provided test script; ordinary `dotnet test` does not execute this suite. |
| ADR-019 | Fail on a missing established root | A disconnected/moved folder must never look like deleting every file. An intentionally emptied existing folder still synchronizes removals. |
| ADR-020 | No standalone local commits while offline | The current cycle fetches before planning and leaves offline work as original local files until connectivity returns. A durable offline journal can extend this later. |
| ADR-021 | SDK 10.0.405 / runtime 10.0.16 for initial distribution | Use the serviced .NET 10 release documented in [Microsoft's release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json). Keep future distributions serviced and record the versions actually validated. |
| ADR-022 | Optional profile account through private-cache `credential.username` | A user-reported GitHub “Repository not found” error was reproduced outside the app with a different saved account. Select the intended login independently of commit author and repository owner. Do not change global Git configuration, embed credentials in URLs or reset the baseline when changing accounts. |
| ADR-023 | Explicit GitHub sign-in delegates to GCM | Let users initiate browser sign-in for a selected account while keeping background sync noninteractive. GCM stores credentials; the app never collects or logs token values. HTTPS github.com is supported by this button; other hosts and SSH keep their existing authentication tools. |
| ADR-024 | Repo-native vector branding and embedded multi-size Windows ICO | A simple cloud-and-Git mark stays readable at tray sizes and matches the application's blue palette. Keep an editable SVG and deterministic Windows/WPF rendering script; commit its generated ICO/PNG as runtime assets. Use the same artwork for PE, window/taskbar, tray and sidebar; own/dispose the cloned native tray icon explicitly. No image service or runtime image library is needed. |
| ADR-025 | Commit, summarize and version each completed change set | The user requires a Git commit and change summary after each change. Record release notes and validation, apply semantic versioning, and report the resulting version/commit. The pending account-selection/browser-login functionality makes the first batch under this policy a compatible feature release, 0.2.0; earlier 0.1.1/0.1.2 artifacts were local previews. Application version metadata comes from Directory.Build.props and the UI derives its label from the compiled assembly. |
| ADR-026 | Readable ordinary files; archive only files above 80 MB | Supersedes ADR-008's published hashed-object layout. Store ordinary files at original Git paths, keep only large numbered gzip fragments under `.gitdrive/archives`, and put metadata/recovery tools under `.gitdrive`. Users can open ordinary files without the app and recover large files with standard tools or the included standalone PowerShell script. |
| ADR-027 | Protocol v2 only; application 1.0.0 | The user explicitly said backwards compatibility need not be provided. Remove legacy-reader/migration work, reject old formats/baselines and use fresh profiles/current-format branches. The persistent-contract break requires an application MAJOR bump. This version number does not change the preview/readiness status. |
| ADR-028 | Private verified payload cache before publishing readable trees | Capture/cache outside the Git checkout before pruning, renaming or overwriting paths, then materialize the desired raw files/fragments and force-stage the tree. Rehash actual ordinary files on fetch to support manual Git edits. Private Git attributes disable filters and line conversion, and user ignore rules never suppress stored data. |
| ADR-029 | Distinguish an uninitialized Git tree from a managed empty snapshot | The user's remote branch contained an empty commit tree while private state still described protocol v1. Refresh before loading the baseline; absent branches/empty trees upload current local files without stale deletion history. Keep any existing empty commit as an ancestor during normal sync. A valid zero-file v2 manifest still propagates intentional deletion. Unsupported nonempty branches remain rejected. |
| ADR-030 | Archive local state for explicit re-initialization | Preserve originals/settings/binding and remote history. Acquire the profile lease, validate cache ownership and containment/reparse safety, move cache/owner/baseline/staging to a unique maintenance backup and roll back failed moves. Restart ordinary sync after success. No legacy parsing or profile rebinding; retained backups use disk and may retain old data. |
| ADR-031 | Explicit branch-only history removal with a reviewed snapshot | The user chose only GitDrive's configured storage branch. Preserve current reconciled content and conflicts, prepare a parentless commit without pushing, require exact typed branch confirmation, recheck local fingerprints and use an explicit expected-head lease. One-shot attempts prevent retrying stale consent; other branches/tags remain. This is separate from automatic sync and does not promise host-wide erasure or quota reclamation. Application 1.1.0 is a compatible feature release; protocol v2 is unchanged. |
| ADR-032 | Official gh/glab browser onboarding, with optional provider-specific dependencies | The user explicitly requested in-app GitHub/GitLab creation, browser sign-in, private defaults and automatic connection. Delegate OAuth/refresh to provider tools instead of requiring a registered GitDrive OAuth client or collecting tokens. Keep provider commands in Infrastructure behind a generic Application port, scope metadata/global-Git setup to the profile, reject plaintext fallback and use the same host's CLI Git helper for sync. Current command compatibility was checked with gh 2.108.0/glab 1.140.0; those tools are required for provisioned profiles, while existing URL/GCM/SSH profiles keep their current path. |
| ADR-033 | Personal account creation with explicit review and verified connection | Show the verified browser account, name, private checkbox and local folder. Recheck account identity, create an empty personal repository/project with explicit visibility and verify the returned owner/namespace/clone URL/visibility before uploading. No retry/adoption/deletion on ambiguous outcomes. Existing bound profiles create a separate profile/window/folder instead of reusing deletion history. Application 1.2.0 is a compatible feature release; protocol v2 remains unchanged. |
| ADR-034 | Bundle pinned MinGit, gh and glab in the Windows portable package | Supersedes separate end-user CLI/Git installation in ADR-004/032. The user explicitly requested no prerequisite tool installs. MinGit supplies noninteractive Git plus GCM/SSH/shell/certificates; preserve its complete unmodified distribution. Verify pinned official archive SHA-256 values before extraction and retain notices/source references. NativeTools resolves app-relative paths and child-only PATH/config without installing or updating system tools. Publish requires a complete bundle through assembly metadata; source builds may use PATH. Application 1.3.0 is a compatible packaging feature; protocol v2 is unchanged. |
| ADR-035 | Relocated offline package verification separate from live provider testing | Add a headless version/GCM/helper/shell/local-sync report and a package test with spaces/non-ASCII paths, Windows-only PATH and poisoned inherited Git installation variables. Verify default-private UI and incomplete-package rejection. Run the existing suite against bundled Git and reject corrupt download caches. This validates shipped tool wiring without authorizing accounts or modifying hosted repositories; clean-OS and real browser/refresh flows remain manual. |

History-reset concurrency follows [Git's explicit expected-head force-with-lease contract](https://git-scm.com/docs/git-push). Retention warnings follow [GitHub's history-removal guidance](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository): old objects can remain accessible through other copies/references after branch ancestry changes.

## Provider constraints

Git repositories are version stores, and large, frequently changing binary libraries are expensive. File splitting does not change repository size, push limits, rate limits, acceptable-use policy or retention. In particular, [GitHub documents object, push and repository limits](https://docs.github.com/en/repositories/creating-and-managing-repositories/repository-limits); [GitLab describes quota-related push restrictions](https://docs.gitlab.com/user/project/repository/repository_size/). Verify current limits for the chosen host before production use.

No provider-specific quotas are hard-coded into the protocol. The app surfaces Git push failure and retains the prior local baseline. Extremely large logical files can exceed a host's entire push limit even though every compressed part is below 50 MB. Multi-commit object uploads need a separate protocol design; v0.1 does not claim to solve this.

## Existing license

The initial repository contained the GNU GPL version 3 license. Keep it unchanged. The project metadata declares GPL-3.0-only; there was no owner-provided permission to relicense the project.


## ADR 036 · Portable startup

Keep the tray app in the logged-in user session. Version 1.8.0 replaces the earlier marker default with one package-local profile list and one optional user Startup shortcut that honors each profile's startup choice. Import legacy state explicitly to avoid running two clients against the same folder. Refuse to publish over portable data.

## ADR 037 · Codeberg

Use [Forgejo’s preconfigured GCM integration](https://forgejo.org/docs/v17.0/user/authentication/oauth2-provider/) with the bundled helper and a narrow API adapter. Browser access can be broad. Show the [private usage guidance](https://docs.codeberg.org/getting-started/faq/) before creation. Keep SSH available for existing repositories.


## GitDrive 1.5.0

- Pause sync for review before mass deletions, high-entropy overwrites, widespread extension changes or large batches. Require fresh approval when files change.
- Add per-profile thresholds and two-way exclusions. Existing excluded files stay in place.


## GitDrive 1.6.0

- Browse storage-branch snapshots, file versions by path and deletions within 30 days. Preview UTF-8 text and export verified files, including large archives.
- Review single-file and point-in-time restores, retain verified local backups, check branch and local changes, and use normal forward commits.

## Storage inspection in 1.7.0

Count logical included bytes separately from local cache and history. Group duplicates by SHA-256 and length without automatic cleanup. Ordinary branch edits are supported, so report metadata drift separately from invalid objects or damaged archives. Check each distinct archive directly from the refreshed checkout even when staging is healthy. Preserve the previous success on failure. Use the existing worker clock to keep scheduling portable. No system task or protocol change is required.

## 1.10 portable diagnostics and review

Use a typed event allowlist for persistent diagnostics instead of logging arbitrary process output. Keep auto-preservation independent of interactive review so unattended clients can finish. Resolution is a local edit with backups, subject to normal publication and safety checks. No change to protocol v2.

## 1.11 portable recovery policy

Use a phase journal and fresh three-way reconciliation on interruption. Replaying a previously prepared file list could destroy edits made after a crash. Keep metadata caching advisory and preserve a separate uncached verification path. The Windows host owns lifecycle event subscriptions. All durable additions reside beside the private baseline and no new service, scheduled task, machine-wide installation or repository format is required.

## 1.12.0 · One-way and mirror semantics

Backup and download retain destination extras. Mirror explicitly prunes within scope and requires approval for replacements and deletions at any threshold. Destination changes outside the shared baseline require review before replacement. Inbound operations retain verified recovery copies. Existing restore and history-reset paths assume two-way reconciliation, so restrict them to that mode. Backup aliases use the source leaf name and refuse collisions. Multiple sources share a single storage branch and portable profile lease. Interval schedules run inside GitDrive and restart with the worker. No scheduler installation, new provider dependency or repository format change is required.

## PortableApps edition

Build the PortableApps edition separately from a clean self-contained publish. Use the official installer compiler and a small NSIS launcher that waits for the desktop process and forwards its exit code. This keeps menu detection active while GitDrive runs in the tray. Reuse the catalog and relative path format under Data without changing storage protocol v2.

## 1.14.0 · Portable profiles and removable drives

Keep a separate configuration backup before replacing an application folder. On first opening an existing catalog with a new version, GitDrive saves its settings before making changes under GitDriveData/settings-backups. The automatic copy cannot protect files already removed during an upgrade.

## 1.18.0 · Storage estimates

Base warnings on the stored baseline and report provider measurements separately. Keep volume reservations in process and release them in finally even after cancellation. Revalidate each cleanup inventory under the lease. Permit only known profile targets and marked spools. Optimize without rewriting refs or pruning unreachable objects. Retain the single private directory layout for standalone and PortableApps editions.

## 1.16.0 · Shutdown and interruptions

Preparing a drive stops admission across this instance. Finish or cancel active transfers and dispose watchers and leases before prompting for Windows Eject. The executable itself can hold the volume until the process exits. Only running profiles receive a final pass. Preserve pause, review, network, power and queue policy. A failed manual publication may have reached the server, so require review and a fresh reconciliation. A local re-initialization can safely reverse known private moves where exactly one of each pair exists. Export only fixed diagnostic messages because Git errors can include private details.

## 1.17.0 · Independent browsing and local retention

Use a second private repository with its own lease. Sharing the live checkout could race resets and file verification. This costs local storage and an initial download. Use the same credential infrastructure, separate the browser's staging from the sync worker and never materialize from an index entry. Treat the live branch as authoritative before restore. Use unique matching content for rename suggestions. Folder restores are additive to preserve newer files. Require explicit cleanup approval and recorded inventories of verified backups. Keep pre-1.17 backups outside cleanup because their original file inventories are unknown. All new state travels within the existing profile directory in both editions.

## 1.15.0 · Scheduling and transfer controls

All schedules run inside GitDrive. The app must be running and the profile enabled and resumed. Windows startup remains optional. There is no background service or Task Scheduler entry.

## 2.1.0

Repository protection is opt-in per profile. Use passphrase-protected age identities and no machine-bound auto-unlock. Never write secrets to settings, command arguments or logs. Allow independent recovery with the packaged helper. Do not silently downgrade an encrypted binding.

## 2.2.0

Use an immutable recipient set per connected profile. Change keys by starting a new repository after review. This avoids trusting incoming recipients and avoids rewriting another device's history. Passphrase replacement only changes one protected copy. Windows idle lock is an optional session setting.

## 2.2.1

Use .NET single-file compression so the desktop executable stays below 100 MB without requiring an installed runtime or trimming WPF dependencies. The limit covers installed files, including the PortableApps launcher. The ZIP and installer are delivery containers. Keep reports outside the package to avoid changing runtime files or including build-machine paths. Compression can add startup work.

## 2.2.2

Simplify the Options sidebar by grouping existing pages under App settings and Status & monitoring. Remove repository discovery and backup retention management while keeping direct connections, personal repository creation and history recovery. Existing trusted bare folder bindings remain usable. New connections use remote URLs. Existing recovery files are left untouched.

## 2.3.0 • Protection before connection

Users could connect a profile before finding the encryption settings. Separate the three steps in Options and require an explicit choice. An incomplete, keyless draft asks again after restart so it cannot silently resume a readable setup. An existing protected key still requires unlocking. Keep the same portable profile schema and avoid a second settings dialog.
