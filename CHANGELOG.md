# Changelog

Each completed change set is summarized here, validated and committed to Git. Versions follow the policy in [AGENTS.md](AGENTS.md): PATCH for compatible fixes/refinements/maintenance, MINOR for compatible features, MAJOR for breaking changes. Application and storage-protocol versions are separate.

## 2.3.0

- Split Profiles, Encryption and Connection into separate pages in Options. Adding or duplicating a profile opens Encryption.
- Require an explicit readable or encrypted choice before first connection, repository creation or folder copy. Encrypted setup requires a verified key backup.
- Show the selected protection next to the repository settings and move Review folder copy there. Saved connections retain their existing settings.

## 2.2.2

- Split Options into App settings and Status & monitoring. Remove Repository browser and Recovery backups.
- Keep direct connections, personal repository creation, history and verified pre-restore copies. Existing files and trusted profile bindings stay in place.
- Verified the two-section sidebar and both relocated packages. The suite passed 61 checks initially and the private lock test passed separately after correcting its fixture.

## 2.2.1

- Compress the self-contained Windows desktop executable in both portable editions. All bundled tools remain available offline.
- Report installed file sizes in CSV, warn above 90 MB and block any file at or above 100 MB. Check extracted packages again after relocation.
- Verified the 75.92 MB desktop executable in both relocated packages. All 62 regression checks and five size boundary cases passed.

## 2.2.0

- Verify an independent backup with a fresh decryption challenge. Change the local passphrase and optionally lock after 15 minutes of inactivity.
- Authorize multiple device keys before connecting. Pin public keys in portable settings and check them against the encrypted snapshot.
- Review a folder copy into a new repository, then verify a fresh checkout before connecting. Use this for encryption, readable export or key rotation without rewriting history.

## 2.1.0

- Add optional age encryption for repository content, filenames and manifests, with protected portable identities and locked startup.
- Bundle a standalone recovery command and license notices in both formats. Keep readable v2 as the default.

## 2.0.0

- Publish the Windows ZIP and PortableApps installer, refresh the gallery and explain the upgrade from standalone profiles. Checked both download links and package digests.
- Remove standalone profile launch and the AppData and folder import controls. Existing portable catalogs, exports and repository format v2 remain supported. Old shortcuts stop before starting synchronization. Old data stays untouched.
- Passed all 60 checks and tested both relocated Windows packages, including rejection of old background shortcuts.

## 1.23.2

- Remove obsolete portable marker instructions from setup and regeneration guidance. Confirmed both profile import options and explicit standalone launch remain available in 1.23.1.

## 1.23.1

- Publish both Windows downloads and refresh the 19-image gallery with Repository browser and Performance. Verified both packages after relocation, public links and SHA-256 digests.
- Link to the independent macOS alternative and explain why large files may be incompatible. Verified the project link and documented storage differences. Cross-app sync remains untested.

## 1.23.0

- Add profile-specific bounded parallel file hashing, incremental file rename invalidation, verified checkout reuse, configurable full verification and gzip effort, and scan statistics. Keep protocol v2, the strict 80 MB threshold, the 50 MB part cap and both portable layouts.

## 1.22.0

- Add a profile-local repository browser with verified accounts, filtered repositories, private-by-default namespace creation, and an isolated branch check. Support GitHub, GitLab, Codeberg, self-hosted GitLab, Gitea and Forgejo, plus explicitly trusted bare Git folders. Keep protocol v2 and both portable layouts.

## 1.21.0

- Passed 58 isolated checks, both relocation tests and ZIP upgrade and rollback trials from 1.19.0 and 1.20.0. Both packages are unsigned. See VALIDATION for remaining manual checks.

- Enable long paths on private Git commands so deeply nested portable installations can stage and check out longer names.

- Add opt-in release checks, a stable or preview feed, package selection by portable layout, verified downloads and explicit installation review. Back up ZIP application files for rollback, hand off PortableApps installation to the user and verify tool inventories. Include appearance and alert preferences in full catalog backups.

## 1.20.0

- Verify compressed archives on interrupted sync, validate exact private Git tree spelling and reject ambiguous Unicode names. Guard hard links on Windows, defer eligible busy files and surface actionable issues in Options. Keep storage protocol v2 and both portable layouts.

## 1.19.0

- Add a shared dashboard with per-profile controls, transfer totals, global and timed pauses, searchable activity, filtered exports, quiet hours, appearance preferences and manual release checks. Keep individual sync policies intact and store settings under the portable data root.

## 1.18.0

- Account for the history cache and profile footprint, sample growth, estimate outbound changes and compare hosted usage. Reserve volume space across active sync plans. Support optional history caching, reviewed cleanup, Git verification, local repacking and analysis of file versions. Preserve portable layouts and protocol v2.

## 1.17.0

- Browse through an independently leased private Git cache, index first-parent logs incrementally and warm per-commit file indexes in the background. Support offline reading, search, comparisons, snapshot export and guarded multi-file or folder recovery. Keep backup retention local, protected and explicitly reviewed. Preserve protocol v2 and both portable layouts.

## 1.16.0

- Drain or cancel workers before exit. Offer a guarded final pass for active profiles. Journal restores and history removal separately, require review after interruption and roll back interrupted private re-initialization moves. Keep diagnostic exports free of identifiers and preserve both portable layouts and protocol v2.

## 1.15.0

- Scheduling and transfer controls. Store per-profile calendar and event rules, optional catch-up, quiet hours, power and cost gates, pause deadlines, retry delays and priority. Share a bounded priority queue in the desktop host. Pace direct Git HTTPS through an endpoint-restricted loopback relay only when explicitly enabled. Keep scheduling in process and the repository format unchanged.
- The Windows build, calendar UI persistence, isolated trigger tests, priority queue, timed pause, relay endpoint checks, pacing and nine-image gallery passed. Physical drive swaps, actual metered-network and battery transitions, hosted transfer speeds and multi-day runs remain unverified.

## 1.14.0

- Portable profiles and removable drives. Add catalog-only exports, paused imports and restore, first-open settings backups, appearance and enable controls. Resolve portable paths, identify external Windows volumes and check availability before scanning, publishing and applying. Keep host credentials separate.
- Build and synthetic Portability tab smoke including manual backup passed. The isolated suite exercised imports, restore, invalid input, path variables and wrong volumes. Physical USB swaps and host sign-in remain untested.

## 1.13.1

- Add direct downloads for the standalone Windows x64 ZIP and PortableApps installer to the website and README.
- Refresh the screenshot gallery and quick start instructions for both formats. Verify the build, packaged screens and responsive layout.

## 1.13.0

- Add a Windows x64 PortableApps.com installer alongside the existing ZIP. Include a menu launcher, icons, help, source and the complete tool bundle.
- Separate profiles and files under Data, restrict sync folders inside the package and target the launcher for optional Windows startup.
- Add layout, relocation and package checks. See docs/VALIDATION.md for results.

## 1.12.0

- Add per-profile backup and download without pruning, plus both mirror directions with mandatory destructive-change review and verified local recovery copies.
- Add multiple existing backup folders, selected folders, include patterns, scheduled and manual runs and optional preview with single-use approval.
- Keep portable settings, watchers and baseline tracking isolated by profile. Retry brief Windows sharing failures when saving private JSON.
- Verify using isolated Git repositories, WPF Options automation and the portable bundle checks described in docs/VALIDATION.md.

## 1.11.0

- Added per-profile hash caching with periodic full scans, file event invalidation and fresh checks before mutations.
- Checkpoint normal sync, reconcile interruptions from current files, check disk budgets, retry Windows sharing violations and clean recognized private spools under the profile lease.
- Handle network transitions, sleep, resume and shutdown in the Windows shell. No additional installation, service or storage protocol change.
- Verified 40/40 isolated tests, Release build, offscreen Windows UI, documentation links and the screenshot gallery. Physical power, network and low-disk conditions still need field validation.

## 1.10.0

- Added dashboard transfer progress, rate and time estimates, a pending plan, offline retry countdown and Windows tray warnings.
- Added searchable, bounded activity history with a privacy-filtered export and an explicit conflict review tab with guarded choices and verified backups.
- Verified the Release build, 37 local regression checks, offscreen Windows UI and documentation links. Portable storage remains protocol v2.

## 1.9.1

- Combined the profile picker and connection form under **Options → Profiles & connection**. The tray opens the same window. The selected profile name remains visible across settings tabs.
- Moved adding, renaming, duplicating, importing and removing profiles into the shared view. Each profile keeps its own draft and sync state. New profiles open for setup in place.
- Updated the guide and screenshots. Verified the Release build, 36 isolated tests, inline profile actions, isolated drafts, tray navigation, shutdown and local gallery.

## 1.9.0

- Simplified the dashboard to show the profile, sync status and controls, folder and repository links, storage branch and recent activity.
- Moved connection settings, storage, history and recovery, sync safety, Windows startup, profiles, re-initialization and history removal into one tabbed Options window. Kept separate confirmations for maintenance.
- Storage and History wait for the active sync pass. Leaving an inspection releases its session before eligible sync resumes. Updated the guide and gallery with synthetic Windows screenshots.
- Verified a clean Release build, 36/36 isolated tests, offscreen navigation and shutdown, documentation links and the gallery at five widths.

## 1.8.2

- Add a short introduction and project link to the recovery guide included in each storage snapshot.

- Finish an active sync before opening History and recovery. Skip idle waits and leave pending safety reviews unapproved.
- Retry temporary Windows access errors when moving and cleaning staging directories. Preserve the old cache during replacement and prevent cleanup locks from masking cancellation or a successful install. All 36 checks passed on rerun. Verified guide publication in an isolated repository.

## 1.8.1

- Show Git commit subjects alongside snapshot dates and IDs in History and recovery, including date searches. Wrap long subjects, show a fallback for empty messages and reveal the full hash on hover.
- Keep file version and deleted-file lists separate from the snapshot columns. Refresh the recovery screenshot and guide. The Windows build, 34 regression tests and UI smoke checks passed.

## 1.8.0

- Store all managed connections beside the executable in profiles.json by default. Keep per-profile state and portable folders separate. Preserve explicit standalone --data-dir launches.
- Add concurrent sync windows, profile management, shared or separate tray icons, per-profile controls and selective Windows startup.
- Import AppData and legacy profiles under a lease with binding and baseline validation. Require activation before the imported profile syncs.
- Protect packaging from personal state. The Windows build, 34 regression checks, published UI smoke renders and responsive gallery checks passed.

## 1.7.2

- Recover abandoned Windows index locks in ownership-checked private GitDrive caches. Preserve the lock contents and leave fresh, held or uncertain locks in place.
- Give local Git index writers a short grace period during pause or shutdown and wait for Git to exit. Clear inherited Git directory, worktree and index overrides.

## 1.7.1

- Show live sync badges on the tray, window, taskbar and sidebar. The tray tooltip names the state. Pending reviews have a dedicated warning symbol.
- Make Your connection collapsible. Saved profiles start compact with folder and branch visible. Pause and resume remain accessible.
- Check all six icon states and both connection layouts in the portable UI probe.

## 1.7.0

- Added Storage with offline folder sizes, last synced payload, archive savings, Git object usage, staging and backup totals.
- Added read-only duplicate review with Explorer selection and opt-in monthly or manual verification of Git objects and current archive contents.
- Deferred scheduled checks until storage initializes. Retry brief Windows cache directory locks during re-initialization and rollback.
- Updated the portable guide and screenshot gallery. Storage protocol v2 is unchanged.

## 1.6.2

- Streamline the README, move detailed instructions into the user guide and include four Windows screenshots with synthetic data. Keep screenshots and the guide in the portable ZIP.
- Prepare a responsive GitHub Pages site with an interactive screenshot gallery, storage example, setup instructions and FAQ. Deployment is manual.
- Verify local links, browser behavior across five viewport widths, the Windows build and offline UI renders. No sync protocol changes.

## 1.6.1

- Automate local annotated release tags from the committed application version. Skip unchanged versions and preserve existing tags. Document installation and verification for new clones.
- Tag the previous 1.6.0 release at 4971371. Storage and synchronization behavior are unchanged.

## 1.6.0

- Browse storage-branch snapshots, file versions by path and deletions within 30 days. Preview UTF-8 text and export verified files, including large archives.
- Review single-file and point-in-time restores, retain verified local backups, check branch and local changes, and use normal forward commits.

## 1.5.0

- Pause sync for review before mass deletions, high-entropy overwrites, widespread extension changes or large batches. Require fresh approval when files change.
- Add per-profile thresholds and two-way exclusions. Existing excluded files stay in place.

## 1.4.0

- Add optional per-profile Windows sign-in startup in the tray using a removable user shortcut. Keep the installation-free ZIP and allow an optional portable.txt profile beside the executable.
- Add Codeberg HTTPS browser sign-in, private-by-default personal repository creation, verified automatic connection and usage guidance through bundled GCM and the Forgejo API.
- Exercise shortcut changes, portable selection, all three setup flows and Codeberg HTTP behavior offline. Storage protocol v2 stays unchanged.

## 1.3.0

Compatible Windows packaging feature; storage protocol v2 is unchanged.

- Bundle Git for Windows MinGit 2.56.1.windows.2, including Git Credential Manager 3.1.0, OpenSSH, shell and supporting files, plus GitHub CLI 2.108.0 and GitLab CLI 1.140.0. Users of the complete Windows package need no separate Git/CLI/.NET installs.
- Resolve app-relative executable paths and prepend bundled helper/runtime directories only to child PATH. Use a separate app-specific Git system configuration and preserve the user's system PATH, installations and credential infrastructure.
- Require a complete tools folder in published builds through assembly metadata. Missing/malformed bundles fail with repair guidance instead of silently selecting installed tools; development builds retain PATH support.
- Pin official archive URLs/SHA-256 values, validate fresh/cached downloads before extraction, preserve complete upstream distributions/notices/source references, and emit the full portable ZIP. Native binaries remain outside Git.
- Update onboarding to show included tools and hide installation links in packaged builds. Add offline toolchain verification and relocated package/UI checks with system tools removed from PATH, plus resolver/incomplete-bundle regression coverage.

Validation: full Release build passed with zero warnings/errors; 26/26 checks passed using bundled Git. Relocated native/local-sync/UI/private/review checks passed with system tools removed from PATH, including a lone-executable failure check. Corrupt cached downloads were rejected, and anonymous bundled HTTPS reads succeeded against public GitHub/GitLab repositories. Live browser authorization and clean-OS testing remain gaps. See [docs/VALIDATION.md](docs/VALIDATION.md).

## 1.2.0

Compatible GitHub/GitLab onboarding feature; storage protocol v2 and existing Git credential profiles are unchanged.

- Added **Create a repository…** with provider selection, browser sign-in, verified personal account, repository name, local folder and **Private repository** checked by default. Public visibility requires explicitly clearing the checkbox.
- Delegated OAuth and credential refresh to the official GitHub CLI (gh) and GitLab CLI (glab), with prerequisite/helper checks and download links. GitHub device codes appear only in the active sign-in UI with a browser-reopen link; GitLab uses its tool's browser callback.
- Created repositories start empty. Recheck account identity, then verify the returned owner/namespace, HTTPS clone URL and requested visibility before saving settings and automatically starting gitdrive synchronization.
- Keep CLI metadata/configuration scoped to the profile, reject/remove known plaintext credential fallback, clear inherited token/debug overrides and pass credentials directly through the selected host's official Git helper. Existing settings without credentialProvider retain GCM/SSH behavior.
- Creating from an already-bound profile opens a separate profile/window and requires a separate folder. Preserve the existing connection, and retain known successful URL/settings if later local connection setup fails. Never automatically retry uncertain creation, adopt a duplicate repository or delete a successfully created one.
- Added provider-response regressions, native Git helper/environment checks and signed-out/simulated-reviewed creation UI smoke coverage for both providers. Updated regeneration, architecture, decision and roadmap documentation.

Validation: full Release build passed with zero warnings/errors; 25/25 isolated checks passed; self-contained publish and packaged UI/default-private/sign-in/create-result smoke passed. Official gh 2.108.0/glab 1.140.0 command capabilities were checked without signing in. Live browser authorization/creation and second-profile launch remain manual validation gaps. See [docs/VALIDATION.md](docs/VALIDATION.md).

## 1.1.0

Compatible maintenance features and empty-repository recovery; storage protocol v2 is unchanged.

- Fixed synchronization against an existing empty Git tree or a removed storage branch when an obsolete local baseline remains. Current local files bootstrap the branch; valid zero-file GitDrive snapshots still propagate intentional deletions.
- Added **Repository tools → Re-initialize**. Archive the owned private cache, baseline and staging under the profile lease, preserve originals/settings/binding, roll back failed moves and restart ordinary synchronization. Recovery backups are retained locally.
- Added **Remove branch history…**, scoped to the configured storage branch as requested. Preview the reconciled snapshot and counts, preserve pending files/conflict copies, require the exact typed branch name and publish one parentless commit with an explicit observed-head lease.
- Preserve other branches/tags. Reject changed local/remote state, consumed previews and server protection failures; do not retry stale history-reset consent. Explain retained copies/provider caches and the absence of permanent deletion/quota guarantees.
- Extended the packaged UI smoke check with repository-tool/history-dialog renders and exact, case-sensitive confirmation checks. Updated regeneration, architecture, protocol and decision records.

Validation: full Release build passed with zero warnings/errors; 20/20 isolated regression checks passed, including re-initialization rollback, empty-tree recovery, unsynced conflicts, branch/tag scope and concurrent/protected-reset rejection. Self-contained Windows x64 publish and UI/resource smoke checks passed. Read-only live diagnostics confirmed an empty remote tree and stale local v1 state; no live reset/history rewrite was performed. See [docs/VALIDATION.md](docs/VALIDATION.md).

## 1.0.0

Breaking storage change: protocol v2 keeps ordinary files directly usable in Git. The application remains a Windows preview; the major version reflects the changed persistent contract.

- Files up to and including 80,000,000 bytes now live at their original repository paths, with no published hashed copies. Only larger files use numbered `content.gitdrive.gz.000001` fragments under `.gitdrive/archives/<original-sha256>/`, capped at 50,000,000 bytes per fragment.
- Moved the manifest into the reserved `.gitdrive` namespace. User root `manifest.json`, `objects/`, `.gitignore` and `.gitattributes` paths remain ordinary data.
- Added recovery instructions and a standalone PowerShell script to every snapshot. Users can open ordinary files without GitDrive and recover large files with built-in PowerShell/standard .NET or ordinary concatenation/gzip tools.
- Added support for normal Git adds, edits and deletes of ordinary files. The app recomputes their actual metadata on fetch, disables private-cache content filters/newline conversion and force-stages managed content despite user ignore rules.
- Moved the verified content cache outside the checkout and freeze required payloads before pruning or replacing repository paths.
- Per the user's follow-up, no legacy-format compatibility or migration tooling is provided. Use a fresh profile with an empty/current-format branch; unsupported formats fail explicitly.

Validation: 15/15 regression checks passed, including original-path clones, manual Git changes, exact 80 MB / 80 MB + 1 byte behavior, actual 50 MB parts, standalone Windows PowerShell recovery, corruption/path/output guards and existing conflict/race/offline tests. Final build/publish/UI checks are recorded in [docs/VALIDATION.md](docs/VALIDATION.md).

## 0.2.0

Compatible feature release collecting the account-access repair and desktop branding updates previously built as local previews 0.1.1 and 0.1.2. The GitDrive storage protocol remains v1; existing profile bindings and baselines are preserved.

- Added optional per-profile Git account selection and explicit GitHub browser sign-in through Git Credential Manager. Account preferences stay in each private cache; existing settings without the new field remain supported.
- Improved GitHub repository-not-found/authentication errors to explain account access and provide sign-in steps. Added a device-login fallback to the setup guide.
- Added a cloud-and-Git icon for the executable, taskbar/window, notification area and sidebar. The editable SVG and native generator produce eight ICO sizes and the PNG without external image dependencies.
- Added configurable publish destinations so new builds can be created beside running previews.
- Recorded the required commit/changelog/version workflow in the project instructions and regeneration specification.
- Made the desktop version label read assembly metadata, with `Directory.Build.props` as the single source of the application version.

Validation: the account/sync regression suite passed 13/13 checks. The icon preview passed Release build, portable publish, UI/tray-resource smoke checks, all eight ICO-frame checks and exact native executable-icon comparison. The 0.2.0 Release build, publish, executable-version check and UI/tray-resource smoke check passed; the rendered footer displays `Preview 0.2.0`. See [docs/VALIDATION.md](docs/VALIDATION.md). Hosted access authorization and live taskbar/tray observation remain separate manual checks.

## 0.1.0

Initial Windows x64 preview with a clean four-project architecture, automatic Git-backed folder synchronization, three-way conflict preservation, bounded streaming compression/part splitting, and regeneration/protocol documentation.
