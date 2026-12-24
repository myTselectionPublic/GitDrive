# Architecture

## 1.23.0 · Performance

Add profile-specific bounded parallel file hashing, incremental file rename invalidation, verified checkout reuse, configurable full verification and gzip effort, and scan statistics. Keep protocol v2, the strict 80 MB threshold, the 50 MB part cap and both portable layouts.

## 1.22.0 · Repository browser

Add a profile-local repository browser with verified accounts, filtered repositories, private-by-default namespace creation, and an isolated branch check. Support GitHub, GitLab, Codeberg, self-hosted GitLab, Gitea and Forgejo, plus explicitly trusted bare Git folders. Keep protocol v2 and both portable layouts.

## 1.21.0 · Portable updates and maintenance

Add opt-in release checks, a stable or preview feed, package selection by portable layout, verified downloads and explicit installation review. Back up ZIP application files for rollback, hand off PortableApps installation to the user and verify tool inventories. Include appearance and alert preferences in full catalog backups.

## 1.20.0 · Sync issues and restart checks

Verify compressed archives on interrupted sync, validate exact private Git tree spelling and reject ambiguous Unicode names. Guard hard links on Windows, defer eligible busy files and surface actionable issues in Options. Keep storage protocol v2 and both portable layouts.

## 1.19.0 · All profiles, activity and appearance

Add a shared dashboard with per-profile controls, transfer totals, global and timed pauses, searchable activity, filtered exports, quiet hours, appearance preferences and manual release checks. Keep individual sync policies intact and store settings under the portable data root.

ProfileHost owns DashboardWindow, appearance, alert routing and catalog preferences. SyncWorker accepts a separate group pause deadline. SyncEngine snapshots the planned changes on success before resetting the monitor. ActivityHistory stores aggregated metrics only. Profile windows retain a bounded set of file entries for the dashboard. No remote format change is involved.

## 1.18.0 · Storage capacity and repository health

Account for the history cache and profile footprint, sample growth, estimate outbound changes and compare hosted usage. Reserve volume space across active sync plans. Support optional history caching, reviewed cleanup, Git verification, local repacking and analysis of file versions. Preserve portable layouts and protocol v2.

## 1.17.0 · History search, comparison and recovery backups

This supersedes earlier exclusive browsing instructions. Keep history/repository, history/staging, history/index and history/sync.lock beneath the private profile. Use the profile credential adapter and a dedicated local browse ref. Fetch without touching the worker checkout. Read immutable trees by commit ID and join log batches only at a matching first parent. Treat metadata as display hints. To restore, drain the worker, reopen live history under the normal lease and verify the selected commit and branch head. Scope local mutation and baseline edits to the exact selected paths. Leave other edits alone. Keep verified backup inventories outside backup folders. Validate the preview again and check bytes before deleting only reviewed files under the profile lease.

Browse through an independently leased private Git cache, index first-parent logs incrementally and warm per-commit file indexes in the background. Support offline reading, search, comparisons, snapshot export and guarded multi-file or folder recovery. Keep backup retention local, protected and explicitly reviewed. Preserve protocol v2 and both portable layouts.

## 1.16.0 · Safe removal and diagnostics

Drain or cancel workers before exit. Offer a guarded final pass for active profiles. Journal restores and history removal separately, require review after interruption and roll back interrupted private re-initialization moves. Keep diagnostic exports free of identifiers and preserve both portable layouts and protocol v2.

## Product boundary

GitDrive 1.3.0 is a Windows x64 preview that synchronizes complete local files with a dedicated Git branch. Protocol v2 keeps ordinary files directly readable at their original Git paths and archives only files over 80 MB. A local materialized folder provides the transparent file view; metadata and archive fragments never appear there. There is no filesystem driver, drive-letter mount or placeholder hydration. Previous storage formats are unsupported; compatibility and migration tooling were explicitly excluded by the user.

Git is the transport, version store and concurrency boundary. HTTPS/SSH synchronization uses native Git. Separate onboarding adapters call provider APIs through official tools to create repositories; that does not change the sync engine or storage format.

## Dependency direction

```mermaid
flowchart LR
  D[Desktop: WPF + tray] --> I[Infrastructure: Git / disk / gzip / JSON]
  I --> A[Application: sync engine + ports]
  A --> C[Core: models + merge + path policy]
```

| Project | Owns | Must not own |
| --- | --- | --- |
| Core | Storage version/constants, immutable content fingerprints, manifest validation, portable Windows-compatible path policy, pure three-way merge | Git subprocesses, WPF, disk writes, timers, credentials |
| Application | Sync transaction ordering, conflict-preserving workflow, repository/content/workspace/state interfaces, results and status models | Git command details, disk/watcher access, UI state, archive implementation |
| Infrastructure | Private Git checkout, native process lifecycle, streaming archive parts, filesystem snapshots and guarded mutations, atomic JSON baseline/settings, profile ownership/lock, watcher and serialized background worker | WPF widgets or provider-specific product workflows |
| Desktop | Composition root, configuration view, status/activity, tray lifecycle, profile process mutex, folder picker | Reconciliation rules or direct modification of Git storage |

Core uses ordinary .NET models and pure path/string validation. Application coordinates ports without accessing the disk. Infrastructure owns the BCL watcher and reparse-point checks; platform hosts may replace SyncWorker with their own scheduler while keeping SyncEngine. Infrastructure uses portable .NET/Git APIs, but its final replacement concurrency guarantees are tested only on Windows.

Desktop owns its visual assets. A canonical SVG under `Assets/` generates a committed multi-size ICO and dashboard PNG through `scripts/build-icons.ps1`. The executable's PE icon, `Window.Icon` and native tray icon share that ICO; both ICO and PNG are embedded WPF resources so single-file publishing does not need loose images. `DesktopIcons` clones the native tray image before closing its resource stream, chooses the system's small-icon dimensions and keeps its handle alive through NotifyIcon disposal. This dependency remains entirely in the Windows shell.

## Runtime storage

```text
Files/<folder>/                     # visible complete files, or an external folder
profiles.json                       # versioned package catalog, beside GitDrive.Desktop.exe

GitDriveData/profiles/<id>/         # stable ID per profile
  integrity.json                    # local schedule and last successful verification
  provider-auth/                    # scoped gh/glab metadata and isolated Git config; secrets belong in OS store
  recovery-backups/                 # private verified copies
  binding.json                      # immutable repository/folder identity
  baseline.json                     # last published AND applied manifest
  sync.lock                         # exclusive FileStream lease
  repository.owner                  # cache ownership / remote / branch marker
  maintenance-backups/<id>/          # archived local cache, owner, baseline and staging after reset
  disabled-hooks/                   # empty hooks directory
  staging/                          # private capture/restore spools and verified object cache
    objects/<prefix>/<sha256>/       # never committed to Git
  repository/
    .git/                           # native Git objects, refs, credentials config references
    Documents/report.docx            # ordinary original files
    .gitdrive/
      manifest.json                 # current logical namespace / archive descriptors
      RECOVERY.md                   # standalone recovery instructions
      restore.ps1                   # recovery without the GitDrive app
      archives/<sha256>/content.gitdrive.gz.000001
```

No password, access token or private SSH key is stored by GitDrive. The remote URL is stored as supplied after UI validation, which rejects embedded HTTPS credentials. See [Git Credential Manager](https://github.com/git-ecosystem/git-credential-manager) for host authentication support.

One running desktop instance is allowed per normalized data directory. An exclusive file lease also protects a profile from multiple sync sessions. The sync engine has a semaphore so manual and automatic requests cannot overlap. The optional Git account is an authentication preference and is deliberately excluded from immutable folder/remote/branch binding.

## Account selection and explicit sign-in

Each cache initializes its own local `credential.username` from the profile's optional `gitUsername`. Clearing the selection unsets only that local key. No global credential setting or other repository is changed. The commit author remains independent from the login account, consistent with [Git credential configuration](https://git-scm.com/docs/gitcredentials).

For HTTPS remotes on github.com, the desktop provides a user-initiated browser sign-in action implemented by the Infrastructure GCM adapter. It validates the account name and invokes `git credential-manager github login --username <account> --browser --force` with structured arguments, without collecting tokens. The worker is stopped while sign-in is in progress. That subprocess alone allows GCM interaction; ordinary sync commands keep prompts disabled. Authentication output is discarded, sign-in has a five-minute deadline, and application exit cancels its process tree. Successful sign-in updates the profile username and restarts the worker only if it was previously running.

“Repository not found” is an ambiguous host response. Error handling explains URL/account/permission checks and directs GitHub users to account selection and explicit sign-in. It does not interpret the response as proof that a repository is missing. Hosted authentication remains separate from automated tests, which use local Git remotes.

## Browser onboarding and repository creation

Application defines `IRepositoryProvisioner` and provider-neutral account/request/result/prompt records. Infrastructure implements it with `HostedRepositoryProvisioner` and `ProviderCli`; Desktop owns the modal provider/account/name/private/folder review. Personal github.com and gitlab.com accounts are supported. Organizations, GitLab groups and custom hosts retain the existing URL path and are not provisioned by this wizard.

The complete Windows package includes both official gh/glab executables. Unbundled development builds require the selected CLI on PATH. A helper-capability preflight checks `auth git-credential --help` before OAuth. Browser login uses structured arguments with `auth login --web`, explicit host/HTTPS and keyring preference for GitLab. The redirected GitHub flow emits a device code; only that recognized one-time code is forwarded to the UI, which opens a fixed HTTPS authorization URL and supports manual reopening. GitLab's tool opens its own OAuth browser callback. Raw login/diagnostic output is discarded. Login is bounded to ten minutes, API commands to two; cancellation terminates the child process tree.

Each profile scopes CLI metadata through GH_CONFIG_DIR/GLAB_CONFIG_DIR and redirects any CLI global Git setup to its own provider-auth/gitconfig. Ambient token, debug and CI overrides are removed from child environments. No provider secret is written into settings, source, URLs or activity. Known app-owned CLI YAML files are checked before/after commands; detected nonempty token/refresh-token fallback is removed and the operation fails rather than accepting plaintext credential storage. No custom OAuth client, cryptographic protocol or token-refresh implementation is added; credential issuance/refresh belongs to the official tools and OS store. The tools can update their normal OS keyring entries for an authorized account; GitDrive does not log out other accounts or modify ordinary global Git/CLI configuration. See [GitHub CLI login](https://cli.github.com/manual/gh_auth_login) and [GitLab CLI authentication](https://docs.gitlab.com/cli/authentication/).

After browser authorization, GET user identifies the account shown for review. Create rechecks that exact provider/username/ID, validates the portable repository name subset and sends one API command to POST user/repos (GitHub) or projects (GitLab), with explicit private/public visibility and initialization disabled. A successful response must match the personal account/namespace, exact expected HTTPS clone URL and requested visibility. Nonzero, malformed or mismatched results never connect/upload; creation is never automatically retried and an existing name is never silently adopted. An uncertain failure can leave a newly created empty repository; users must check the host before retrying. These endpoints are documented by [GitHub](https://docs.github.com/en/rest/repos/repos#create-a-repository-for-the-authenticated-user) and [GitLab](https://docs.gitlab.com/api/projects/#create-a-project).

Desktop validates the folder before creation, persists the verified URL/username/credentialProvider with branch gitdrive, then automatically starts ordinary sync. An already bound profile opens a separate managed window with independent state and a nonoverlapping folder. The original worker keeps running. Successful creations are not automatically deleted if local setup fails; report their URL/profile path. Confirmed settings are saved even when exit was requested after creation, so a later launch can reconnect.

Native Git commands for a CLI-authenticated profile use its scoped CLI environment and an explicit host-specific helper-list reset followed by `!gh auth git-credential` or `!glab auth git-credential`. This passes credentials directly between Git and the established helper and supports provider-managed refresh; GitDrive never needs to retrieve a token. Credential-provider values are restricted to matching public-host HTTPS URLs. Existing settings without the optional field retain GCM/SSH behavior. Profile identity and protocol v2 are unchanged.

The packaged smoke check renders both providers with private selected and creation disabled before sign-in. Automated provider-response simulations cover verification/failure paths; actual browser authorization, host permissions and create/push acceptance remain manual checks.

## Native tool packaging and resolution

Infrastructure's NativeTools selects app-relative Windows executables: tools/git/cmd/git.exe, tools/gh/bin/gh.exe and tools/glab/bin/glab.exe. It validates the package manifest/paths, rejects linked paths, prepends the Git runtime/shell/CLI directories only in child process environments and clears inherited Git installation paths. A separate tools/gitdrive.gitconfig selects GCM without importing installed-Git system config; ordinary user/global settings and existing credential stores remain available. Provider-specific environments are applied first and bundled paths/config restored last. Existing credential-helper command names resolve through this private PATH, so paths with spaces do not become shell command text. No process-wide or machine PATH changes, global tool installation or runtime downloading occurs.

Publish sets RequireBundledTools metadata on the Infrastructure assembly. A complete published executable requires its sibling tools directory even when system tools exist. An incomplete/unsupported bundle fails with an extraction/repair error. Unbundled source builds retain PATH resolution so the portable libraries remain usable during development and in future hosts; this is not a tested non-Windows host implementation.

scripts/tools-win-x64.json pins official ZIP URLs, versions, archive SHA-256 values, executable/license paths and versioned source references. scripts/bundle-tools.ps1 verifies every fresh or cached download before extracting into checked private staging, rejects escaping/link entries, retains entire upstream distributions/notices and replaces only an owned output tools directory. No native binary enters source control. scripts/publish.ps1 includes .NET and tools, copies notices and produces the full portable ZIP. The toolchain never self-updates; version changes are deliberate source changes requiring regression and package checks. See THIRD_PARTY.md for the retained license/source metadata and public-distribution responsibilities.

NativeToolDiagnostics and --verify-tools perform offline version/GCM/helper/shell probes plus two-client add/edit/delete synchronization in isolated generated directories. scripts/test-bundle.ps1 relocates the full package into a space/non-ASCII path with child PATH restricted to Windows directories and an invalid inherited GIT_EXEC_PATH. It checks all native paths are inside the copy, renders the UI and verifies a lone published executable rejects missing tools. These diagnostics do not load a saved profile, authorize a browser session or use hosted remotes. They leave reports/test state for inspection under the requested directory.

## Synchronization transaction

```mermaid
flowchart TD
  F[Fetch and validate remote R] --> B[Load baseline B or use empty B for uninitialized remote]
  B --> L[Scan complete local namespace L]
  L --> M[Three-way reconcile B / L / R]
  M --> C[Capture local content and validate desired manifest]
  C --> P[Commit and push without force]
  P -->|remote moved, at most 3 attempts| F
  P -->|accepted or unchanged| S[Stage and verify every incoming file]
  S --> V[Rescan local state and check mutation preconditions]
  V --> A[Apply deletes and atomic file replacements]
  A --> W[Atomically save new baseline]
```

Publication precedes local materialization. A rejected push does not change the visible folder or advance the baseline. A capture only creates private objects. If publication succeeds but download/materialization/save is interrupted, the previous baseline remains. The next cycle reconciles the actual local folder and accepted remote snapshot against that baseline. Deterministic conflict names make a repeated conflict plan reuse the same copy.

There is no distributed transaction across the Git host, local files and baseline. The design provides conservative, retryable reconciliation; it does not claim that a multi-file application is atomic. If a local file changes partway through applying a large batch, earlier operations can have completed. The old baseline and remote snapshot let the next pass recover. Rename/write locking closes ordinary Windows writer races, but an external process that deliberately replaces directories or renames a target while handles permit deletion is outside the current guarantee.

The remote branch is fetched before each publication attempt. A failed non-fast-forward push discards only private pending Git state, fetches the new tip and computes a fresh merge using the last applied baseline. Normal sync uses no force push, text merge, rebase or history rewrite. Because originals remain local until publication succeeds, unpublished captures can be recreated.

An absent branch or an existing commit with an empty file tree returns an in-memory `Manifest.IsUninitialized` marker. The marker is ignored by JSON serialization/deserialization and does not change protocol v2. Only in this case does the engine skip baseline loading and compare against an empty baseline: the remote has no managed deletion history. Current local files are uploaded, and an existing empty commit remains a normal ancestor. A valid GitDrive manifest with zero logical files is initialized and propagates intentional deletions. Nonempty unsupported trees still fail before visible files change.

## Explicit repository maintenance

Desktop's maintenance tabs pause/dispose the worker before acquiring a maintenance session. Long scans/archive work run off the UI thread, while application exit cancels the operation, closes the review dialog and waits for cleanup. The same exclusive profile lease prevents overlap with another session.

`ProfileMaintenance.ReinitializeAsync` is an Infrastructure operation. It validates profile identity, owned cache marker, absolute containment and reparse safety, then moves the private repository, owner marker, baseline and staging into a unique `maintenance-backups/<id>` directory. Completed moves are rolled back in reverse order if a later move fails. It never removes originals, settings, binding or remote refs. The desktop then starts ordinary sync, which can publish pending local files. Backups remain on disk for recovery and can retain previous versions. This discards opaque obsolete local state; it does not parse/migrate unsupported metadata or change the profile's bound identity.

History removal has a separate Application workflow through `IRepositoryMaintenance`, keeping Git details in Infrastructure. Preparation fetches the observed remote head, loads the appropriate baseline, scans/reconciles local/remote changes and freezes the desired snapshot. Infrastructure writes its tree and creates a parentless commit using `commit-tree` without `-p`, without pushing or changing remote refs. The engine retains the snapshot, local fingerprints and proposal privately and exposes only an opaque ID plus review details.

The modal review shows remote URL, branch, logical file/conflict counts, reachable commit count and the prepared commit. Exact ordinal branch-name confirmation and a fresh matching local scan are required. The confirmed attempt is consumed once. Infrastructure pushes only `<new-root>:refs/heads/<branch>` with `--force-with-lease=refs/heads/<branch>:<observed-head>`; it never relies on a tracking ref for the lease. A changed remote or branch protection rejects the update and requires a new review. On an unsuccessful push response, a read-only head check can confirm the exact proposed root was accepted. Other branches/tags are untouched. See [Git's explicit lease contract](https://git-scm.com/docs/git-push).

After accepted publication, guarded materialization and baseline saving follow the same safety rules as normal sync. A later local failure reports that the branch was already reset and that local synchronization needs retrying. Normal sync resumes only if it was previously running; a failed operation leaves it paused. Subsequent changes create normal history again. Two-client reconnect/no-op behavior is covered locally; coordinate devices before rewriting a shared branch.

Removing ancestry is not physical erasure: preserved refs, clones, forks, provider caches and local backups can retain content. No remote garbage collection or permanent deletion/quota guarantee is provided. See [GitHub's retention limitations](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository).

## Reconciliation rules

Compare presence and `(original SHA-256, original length)` at each relative path. Timestamps are not used to decide equality.

| Local vs baseline | Remote vs baseline | Result |
| --- | --- | --- |
| Unchanged | Changed | Adopt remote edit/add/delete |
| Changed | Unchanged | Publish local edit/add/delete |
| Same content/presence on both sides | Any | Keep that content/presence |
| Edited/added | Different edited/added | Remote at original path; local at a deterministic conflict path |
| Edited | Deleted | Keep and publish the local edit |
| Deleted | Edited | Restore the remote edit |
| Deleted | Deleted | Keep absent |

A conflict copy is named `name (GitDrive conflict <12 content-hash chars>).ext`, with a numeric suffix if that name is occupied by different content. Identical existing conflict content is reused. Independent renames appear as ordinary additions/deletions and can yield duplicate content; this is conservative.

The combined namespace is validated before publishing. Case-insensitive collisions or a file occupying a directory prefix stop the pass for manual resolution. v0.1 does not invent a lossy normalization for incompatible namespaces.

## File safety

- Scan every file using bounded buffers and deny writes while reading on Windows. Locked or unreadable files abort the pass, rather than disappearing from the scan result.
- Refuse missing established sync roots. A folder is created automatically only before an initial baseline exists. A folder emptied while it still exists represents actual deletions.
- Reject symbolic links, junctions and reparse points, including parent paths. Reject traversal, rooted paths, Windows device names, reserved `.git` paths, trailing dots/spaces and invalid characters.
- Restore each incoming file into a generated temporary file in the visible root. Verify all archives and originals before deleting/replacing user files. Temporary names start with `.gitdrive-tmp-` and are excluded from scans.
- Rescan after staging. If the namespace/content changed, abandon staged files without advancing the baseline. Immediately before each existing-file mutation, hold a Windows handle denying writes, compare content again, then delete/rename. New destinations use non-overwriting moves.
- Never recursively delete a visible folder. Remove only files present in the scanned namespace and empty parent directories created by those paths.
- JSON writes flush the temporary file, then rename it into place. Malformed or unsupported baseline data stops synchronization for initialized remotes; an uninitialized remote deliberately bootstraps current local files. Explicit re-initialization archives baseline bytes without interpreting them.

Validation protects against malformed/untrusted repository paths and objects, but the prototype has not undergone independent security review or fault-injection for every filesystem race.

## Git adapter

Only an empty selected branch or a current-format tree with `.gitdrive/manifest.json` is accepted. Require regular Git blobs with mode `100644` before checkout, reject symlinks/executable/submodule modes and validate the metadata namespace. Ordinary files live at their logical paths, including user `manifest.json`, `objects/`, `.gitignore`, `.gitattributes` and `.gitmodules` files. Fetch disables submodule recursion. The reserved metadata subtree contains only the manifest, recovery resources and recognized numbered gzip fragments.

The adapter initializes a new private repository, marks its ownership outside the checkout and refuses nonempty unowned directories. `git reset --hard` and index/ref updates are confined to this cache. Commands use `ProcessStartInfo.ArgumentList`, run without a shell or visible console window, disable prompts/hooks/signing/automatic GC/`ext` transport, and time out after two minutes. `.git/info/attributes` disables content filtering and newline/encoding conversion for storage bytes.

On fetch, actual tracked ordinary files supply the remote raw-file snapshot. Incremental passes may reuse a previously verified fingerprint for the same Git blob, checkout path, length and modification time within this session. This supports ordinary Git adds/edits/deletes without manually rebuilding metadata. Archived files still use validated manifest descriptors; missing archive fragments fail the pass. Files manually committed raw above 80 MB fail with instructions to add them through GitDrive for splitting.

Before pruning or renaming any private checkout paths, freeze every required representation into the verified cache under `staging/objects`. This prevents a readable file rename/deletion from removing a source needed elsewhere in the same commit. Publication copies verified raw bytes to original paths and archive fragments to `.gitdrive/archives`, writes metadata/recovery resources, and uses `git add --force --all` so user ignore rules cannot suppress files. It validates the resulting tree, skips unchanged commits, then pushes the branch. Pruning never touches `.git` or the visible folder. Historical Git blobs remain. The author is `GitDrive <gitdrive@localhost>`.

Each snapshot embeds recovery instructions and a standalone PowerShell script. The script works without GitDrive/.NET 10, validates destination containment and archive integrity, bounds decompression, and exports to a separate empty folder without overwriting files. Standard concatenation plus gzip is also documented. It is an export tool for the current format, not a legacy migrator.

## Scheduling and errors

The worker starts with a complete namespace walk and can reuse eligible cached hashes. Watcher changes, creates, deletes, renames and overflows enqueue one coalesced wakeup. After a pass, wait at least ten seconds, then wait for a wakeup or the configured periodic interval, then debounce two seconds. Incoming writes may cause one harmless follow-up no-op pass. Complete scans recover from missed events.

Failures retry after an exponential delay of ten seconds to five minutes. Manual requests and network or power transitions wake the retry wait. The UI shows the error and last successful sync. The app does not claim that files were uploaded while offline. No unattended credential dialog is opened; use explicit GitHub browser sign-in or authenticate through the host's normal Git tools.

## Scale and limits

The complete manifest and namespace are held in memory (up to 200,000 file entries). File bytes are streamed in 128 KiB buffers. Incremental scans still enumerate every path. Full scans hash all included local files.

Disk usage includes originals, a current private checkout, Git history, capture/restore spools and incoming temporary files. Archive restore currently joins verified compressed parts into a private spool before decompression. The checks below estimate free space without reserving it. Only owned, marked and structurally recognized abandoned temporary spools are cleaned. Failures leave originals safe, but can leave private or reserved temporary files for inspection after a crash.

Git hosting is finite storage. Compression and chunking satisfy the requested representation but do not change provider contracts, per-push caps or historical growth. See [GitHub limits](https://docs.github.com/en/repositories/creating-and-managing-repositories/repository-limits) and [GitLab storage](https://docs.gitlab.com/user/storage_usage_quotas/). Large multi-part commits can exceed a provider's total push limit; batching a logical file across commits is not implemented.

## Platform evolution

Windows files on demand should use a separate Cloud Files API adapter with hydration callbacks into the content store and a durable journal. Microsoft documents [sync root registration and placeholders](https://learn.microsoft.com/en-us/windows/desktop/cfapi/build-a-cloud-file-sync-engine). Do not advertise a virtual mount before implementing and testing it.

Linux/macOS desktop clients can share the application engine with platform shells and eventually FUSE/File Provider integrations. Android/iOS need platform document-provider integration, secure credential adapters and lifecycle-aware scheduling; mobile background limits prevent simply reusing a permanently running watcher process. Repository format compatibility must hold across all clients.


## Windows startup and Codeberg (1.4.0)

The default package host holds a mutex and an exclusive catalog lease. Each profile owns a window, independent sync session, cancellation scope, account configuration and storage directory. A single shared tray menu aggregates states or shows separate icons on request. The shared user Startup shortcut uses --background and filters by the catalog flags.

The Windows dispatcher serializes catalog changes. Infrastructure writes a temporary file, flushes it and atomically replaces profiles.json before publishing the new in-memory snapshot. Folder identities below Files use package-relative paths in both the catalog and binding. Prohibit duplicate or nested visible folders, executable ancestors and package internals. Transfer only exported profile catalogs through Portability. Keep credentials, files, caches, baselines and backups out of exports.

Infrastructure routes codeberg.org HTTPS sign-in through the bundled Git Credential Manager generic provider. Use the [Forgejo GCM public client](https://codeberg.org/forgejo/forgejo/src/branch/forgejo/models/auth/oauth2.go), loopback redirect, profile-specific GCM namespace and host-specific oauth2 Git username. Only explicit sign-in allows interactivity. A fixed-origin HTTP client disables redirects and cookies and uses a transient bearer header for GET /api/v1/user and POST /api/v1/user/repos. An interactive 401 account read may discard the expired access credential and retry once. Never replay a POST. Verify identity before creation and check owner ID, HTTPS clone URL and visibility before connecting. No OAuth secrets in arguments, settings or activity. Native Git continues using GCM directly.


## GitDrive 1.5.0

SyncFilter matches relative components and prefixes before local hashing. Filter baseline and remote before merging. Add excluded remote entries back only for publication and history reset. Never apply them to the visible folder or advance them in the comparison baseline. SyncSafety inspects the merge before capture and publication. Sample up to 16 KiB of changed local files at least 1 KiB long, skipping common compressed types. Use Shannon entropy above 7.7 bits per byte as a warning signal. Count unique paths in the configurable window. Persist successful samples and safety holds in safety-state.json. SyncWorker waits on an explicit decision or cancellation. Approval requires a matching one-shot ID and identical baseline, local and remote path/hash lists. A stale decision cannot authorize another risky pass.


## GitDrive 1.6.0

The desktop stops its worker, takes the profile lease and opens Recovery using IHistoryRepository and IRecoveryWorkspace. Enumerate first-parent commits from the fetched head and accept only listed revision IDs. Compare raw blob IDs and manifest archive hashes, traverse deletions by parent snapshots, and display commit times locally. Validate trees before private checkout. Cache and verify selected objects, then refresh the current branch before preview. Preserve excluded remote files. Single-file recovery updates only its baseline entry and visible path. Full recovery includes all non-excluded paths. Copy and verify local contents before a one-shot review. Reject stale scans or changed branch heads. Push forward normally and use guarded staged materialization before baseline advancement. No automatic history rewriting.

## History and staging in 1.8.2

History and sync share one private checkout for each profile. Before browsing, cancel worker scheduling and pending approval waits, allow the current pass through baseline persistence, then dispose the worker and release the lease. Application shutdown can interrupt this wait. Recovery takes the lease for browsing. On normal close the prior running state is restored, with a full scan to cover events during browsing.

ObjectStore moves a superseded cache directory aside before installing a verified replacement. On failure it tries to restore the previous directory without overwriting an existing destination. Private staging renames and cleanup retry Windows errors 5, 32 and 33 up to five times with 50 to 800 ms delays. Only cleanup of discarded staging directories tolerates a persistent sharing error. Residual data can occupy space but is outside the active object namespace. No storage protocol change.

## Private index lifecycle in 1.7.2

SyncSession supplies its exclusive lease to the Git adapter. Before refresh, only a leased Windows cache with the expected owner can move an abandoned .git/index.lock. The adapter opens the lock denying other reads and writes, checks its last write through the handle, waits for a minimum age of 30 seconds and defers if any running git process could predate that write. A same-directory rename preserves the bytes. This policy applies only to the private cache and leaves other Git locks alone.

Clear inherited Git working tree, index and repository overrides from child processes. On cancellation, give local index writers up to five seconds to finish with output still draining. Await process exit before releasing the profile. A cancelled operation does not authorize another push. Protocol v2 is unchanged.

## Storage inspection in 1.7.0

SyncSession shares the private repository, workspace, baseline and object store with StorageInspector. The Application layer aggregates fingerprints and computes monthly due dates. The desktop stops its worker for interactive inspection. Scheduled checks run serially before reconciliation. Only the private profile holds integrity.json. Verification streams checked parts through a temporary compressed spool into the same bounded decoder as restore, with a discard sink.

## Windows dashboard and Options (1.9.1)

ProfileHost owns one reusable OptionsWindow for the portable catalog. Each MainWindow retains its own ProfileOptions control, connection draft, inspection state and sync worker. Selecting another profile swaps the control inside the same window. ProfileBar uses stable profile IDs and refreshes the picker on opening. Tray management opens this view directly. The dashboard opens Explorer for the linked folder and uses an HTTP or HTTPS URI derived from the saved remote for the browser. The browser link omits user information, query, fragment and the trailing .git suffix. SSH remotes assume HTTPS on the same host. Unsupported addresses disable the link.

MainWindow.Options coordinates tab selection. Connection, startup and profile controls need no inspection lease. Safety settings require explicit save or review. StoragePage and RecoveryPage derive from InspectionPage. Before either opens, finish the active pass, stop the worker and create a scoped SyncSession. When leaving a page, request cancellation and await completion before disposing the session. Resume only if the worker was running and the operation permits it. Preserve pause on interrupted verification or restore. Maintenance tabs only explain actions until the user explicitly starts the existing confirmation flow. Closing the shared window hides it. Disposing the host releases the window. Adding, duplicating or importing a profile creates its dashboard in the background. The selected profile name remains visible across tabs.

## Observing sync and resolving conflicts

SyncMonitor exchanges immutable transfer snapshots and per-pass change arrays between the engine, native adapters and a throttled WPF view. Git progress is parsed separately from local compression and decoding. The retry clock matches bounded worker backoff. Windows notifications summarize the first failure of a streak and completed conflicts.

Each portable profile stores activity.json (typed counts, categories and timestamps) and conflicts.json (relative paths and the two fingerprints). Conflict reviews are recorded after guarded materialization and before baseline advance. Only the profile lease holder can change the files. Resolution drains a running pass, rechecks both versions, verifies private backups, then applies guarded local mutations. Normal reconciliation handles later remote edits. Never infer ownership from a conflict-like filename alone.

## Reliability in 1.11

- The private hash-cache.json is a rebuildable hint. Match length, UTC write and creation times, relative path, saved baseline and remote fingerprint. A dirty path, changed remote, new file or missing baseline cannot take the shortcut. Watcher overflow, renames, manual sync, failed retries, safety approvals, periodic deadlines and reconnects force full checks. Local mutation still requires a fresh rescan and a per-target comparison. Audit and recovery use the uncached scan API.
- operation.json records a normal pass ID, version, phase and UTC time. Flush and replace each checkpoint before refresh, capture, publication, application and baseline update. Delete the journal after the baseline and safety state are saved. An interrupted or uncertain pass triggers a fresh fetch and full scan. Never use journal contents as commands or overwrite instructions. Re-initialization archives this file, the hash cache and pending conflict records alongside old private state. No multi-file atomicity is claimed.
- Reserve a nominal 16 MB margin per volume in the estimate, add three times outgoing logical bytes and twice incoming bytes to private space and incoming logical bytes to the visible volume. Aggregate shared volumes. This cannot predict remote history or guarantee available space throughout a pass.
- Sweep incomplete private capture, cache and restore spools on session open under the lease. Require an exact marker, a valid random ID, a supported shape and no reparse points. Leave retired caches, unowned names, visible files and backup directories untouched.
- The Windows shell forwards network and suspend/resume events. New passes wait during suspension or network loss. An active pass can finish or fail normally. Session ending requests cancellation and pumps the dispatcher for up to three seconds. The journal covers interrupted normal sync even when graceful shutdown cannot complete.

## Direction and scope in 1.12

Application SyncPolicy selects the three-way planner or a directional file map. SyncFilter limits files on both sides and traverses ancestors of selected folders. Excluded branch entries rejoin the manifest immediately before publication. Download skips publication. Backup skips local mutation. Inbound changes stage and verify recovery copies before guarded application. The pending-action list drives preview, space estimation and safety review.

Infrastructure maps source prefixes to existing folders, watches each automatic root and scans them under one lease. Private baseline JSON records active backup prefixes. Ignore entries for newly added or retired prefixes when loading the baseline. Retained destination extras never join the shared baseline. Manual and interval workers wait before their first pass, separately tracking explicit requests and lifecycle wakeups. WPF edits settings per profile and drains a running pass before switching policy.

## PortableApps edition

The desktop shell resolves the profile root before creating the instance mutex. The ZIP uses its application directory. In the marked App/GitDrive layout, require the launcher and AppInfo and use the sibling Data directory. Startup uses the root launcher. The catalog protects the entire package except Data/Files. Native tool discovery remains relative to the application binary.

## 1.14.0 · Portable profiles and removable drives

Add catalog-only exports, paused imports and restore, first-open settings backups, appearance and enable controls. Resolve portable paths, identify external Windows volumes and check availability before scanning, publishing and applying. Keep host credentials separate.

## 1.15.0 · Scheduling and transfer controls

Store per-profile calendar and event rules, optional catch-up, quiet hours, power and cost gates, pause deadlines, retry delays and priority. Share a bounded priority queue in the desktop host. Pace direct Git HTTPS through an endpoint-restricted loopback relay only when explicitly enabled. Keep scheduling in process and the repository format unchanged.

## Repository encryption in 2.1

Infrastructure wraps the official age library in a bundled Go executable. AgeIdentity passes one request per process through private standard streams. VaultMap adapts the logical v2 snapshot below reconciliation. Sync and history use separate leased disposable plaintext caches. Desktop controls identity lifetime. Locking stops future cryptographic operations and does not erase the visible folder or guarantee removal of in-flight buffers.

## 2.2 recovery workflow

SnapshotCopy freezes fingerprints from one folder and captures verified content. It checks for an empty remote before preparation and publication, uses ordinary Git push, then fetches into a second owned cache and verifies restored bytes before connecting the new profile. No remote rollback is attempted after a failed verification. AgeIdentity delegates recipient parsing and backup proof to the bundled helper. Passphrase changes verify a sibling key file before replacement.

## 2.2.2 · Options

The WPF tab template renders section labels on the first item of each group. All 17 pages share the original TabControl and busy-state gates. The provider repository catalog and recovery copy retention manager are retired. The connection flow still probes the branch independently. Restore operations keep the existing verified file copies without registering them for cleanup.
