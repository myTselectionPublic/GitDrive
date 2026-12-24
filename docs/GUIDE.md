# GitDrive user and build guide

[Project overview](../README.md) · [Safety](#sync-safety) · [Recovery](#history-and-recovery) · [Build from source](#build-and-verify)

## Run

Extract the complete `GitDrive-2.2.1-win-x64.zip`, then open `GitDrive.Desktop.exe`. For a local build, the executable is at `artifacts/v2.2.1/win-x64/GitDrive.Desktop.exe`. **Git, Git Credential Manager, SSH, GitHub CLI, GitLab CLI and .NET are included; users do not need to install them separately.** Keep the `tools` folder beside the executable. Moving only the executable produces an incomplete package and a repair message.

Bundled versions: Git for Windows MinGit 2.56.1.windows.2 (GCM 3.1.0), gh 2.108.0 and glab 1.140.0. GitDrive uses these copies directly, without changing system PATH or installing global tools. A development build can still use installed tools; publishing creates the complete package. See [third-party notices and source references](THIRD_PARTY.md).

Earlier hashed-only repositories and baselines remain unsupported. Use a current-format or empty storage branch. Create a separate profile to change a bound folder, repository or branch.

### PortableApps

In the [release downloads](https://github.com/myTselectionPublic/GitDrive/releases), look for GitDrivePortable_2.2.1_English.paf.exe. This is an independently packaged Windows x64 build. Open it directly or use **Apps → Install a New App** in the PortableApps.com Platform. Choose your PortableApps directory, then launch **GitDrive Portable** from the menu or open GitDrivePortable.exe.

| Inside GitDrivePortable | Contents |
| --- | --- |
| App/AppInfo | Menu metadata and icons |
| App/GitDrive | Windows application, offline documentation and bundled tools |
| Data/profiles.json | Profile catalog and connection settings |
| Data/GitDriveData | Private caches, recovery copies and per-profile state |
| Data/Files | Default user folders |
| Other/Source | Launcher and installer source files |

For this edition, references below to profiles.json, Files and GitDriveData beside the executable mean the corresponding locations under Data. Keep personal files out of App and Other. Quit from the tray and back up Data and external folders before upgrading in place or ejecting the device. Allow room for the Git caches and local copies. Host credentials and optional Windows startup shortcuts stay on the PC. Sign in again or recreate the shortcut after changing machines or drive letters.

To migrate from the ZIP, quit both copies. With an unused destination, copy profiles.json, GitDriveData and Files together into GitDrivePortable/Data. Leave the original intact until you verify each profile. Avoid running two copies against the same external folders.

To build, install [PortableApps.com Installer](https://portableapps.com/apps/development/portableapps.com_installer) 3.9.26 in a separate build folder. From PowerShell in the checkout, run the following command.

    .\scripts\publish-portableapps.ps1 -InstallerDirectory C:\BuildTools\PortableApps.comInstaller

This publishes into a fresh artifacts/v2.2.1/PortableApps directory, compiles the root launcher using the supplied NSIS compiler and creates the English .paf.exe. Choose a fresh -OutputDirectory when rebuilding. To test it, run scripts/test-bundle.ps1 with -ArchivePath pointing to the .paf.exe and -InstallerDirectory pointing to the same build utility. Distribute only the generated installer after checking the [third-party obligations](THIRD_PARTY.md).

### Portable profiles and removable drives

Keep a separate configuration backup before replacing an application folder. On first opening an existing catalog with a new version, GitDrive saves its settings before making changes under GitDriveData/settings-backups. The automatic copy cannot protect files already removed during an upgrade.

Use Options → Portability to view paths, free space and external folders, set a profile symbol and color, disable syncing, or export one or all profiles. Use a new JSON filename outside synced folders. The export contains repository locations, account names, folder names, paths and sync settings. It excludes credentials, files, caches, baselines and activity. Treat it as private. Sign in separately on each computer.

Import adds paused profiles with new IDs. Review the destination, direction and account before resuming. Use an empty target or non-overlapping folders. Restore replaces the catalog after making a backup, requires paused profiles and exits. Reopen to review. It preserves compatible bindings and files. Windows startup must be enabled again. Move the entire data set for a migration that needs existing history and baselines.

For the primary folder, use Files/Name or %APPDIR%/Files/Name relative to the portable settings root (Data in PortableApps), %DRIVE%/Name for a sibling on the same drive, or %USERPROFILE%/Name. Add path also resolves these variables for existing backup sources. Paths under Files travel with the package. External sources retain resolved paths with a Windows volume serial when available on non-system disks. Reopening checks changed drive letters. Always review external folders after moving and keep independent backups. A missing source blocks the pass. Quit from the tray before unplugging the drive.

### Safe removal and diagnostics

Use **Prepare for safe removal** in the tray to finish active work or cancel it. This stops all profiles in the current instance. Pending changes can remain. Wait for the process to exit and use Windows Eject. **Sync all and exit** runs one full pass for each running profile, respecting safety reviews and restrictions. It warns about inactive connections or errors. Close editors first so later writes are not missed.

**Options → Diagnostics** finishes any active pass, checks local access, the 16 MB minimum space margin, bundled executables, private cache ownership and Git read access, then resumes previously active sync. Public access does not prove a specific login or write permission. Export saves only fixed messages. The storage verification tool remains the full integrity check.

After an interrupted restore or branch reset, inspect both sides and recovery-backups before acknowledging the interruption in Diagnostics. Resume manually for a new scan. An interrupted re-initialization reverses known private moves under the profile lease and stops on ambiguous state. No journal can trigger a push.

### History search, comparison and recovery backups

**History & recovery** fetches a second copy of the branch into the private history directory. Allow space for Git history, indexed metadata and checked-out snapshots. Refresh checks for new commits. If the remote cannot be reached, previously fetched snapshots remain available with an offline label. This cache can retain older file contents even after a history reset. Live restore needs the current branch.

Expand **Search history** to filter commit messages, author names, IDs, file paths and inclusive local dates. Filename search finds snapshots containing a match. Pages show up to 100 entries. Ctrl-click two snapshots or mark one and select the other on another page. **Compare two** lists additions, modifications, deletions and unique same-content renames. Filter by type, then compare verified image previews or the first 64 KiB of text side by side. Dots mark different line positions, including shifted lines after an insertion.

Select a snapshot to export its included files to an empty folder outside the profile. A cancelled export may leave verified files there. Ctrl-click files from one snapshot to restore a selection. To restore a folder, select a snapshot, type a relative directory such as Documents in the path box and choose **Restore folder**. This restores the files in that snapshot without pruning later additions. Only whole-snapshot restore can prune other files.

**Options → Recovery backups** lists verified operations recorded since 1.17. Use Load backups, toggle protection, then save limits and preview. Set days to 7, 30, 90 or 365, keep the latest N operations or set a total decimal MB limit. Zero disables each limit. Any exceeded limit can mark an operation. Protected copies count toward limits and remain even when they exceed them. Pause the profile and explicitly confirm cleanup. No scheduled deletion runs. Unregistered older or partial backups require manual review. A changed backup, stale preview or pending operation blocks cleanup. An interruption may leave part of an approved cleanup on disk.

### Storage capacity and repository health

Open **Options → Storage → Capacity** to see logical lengths, including excluded source files and all private state. All profiles totals connected profiles with available folders. Active totals may change. Growth records the most recent scan on up to 90 UTC dates. A jump over 25% and 100 MB flags rapid growth. Largest files uses the included file set. The outbound estimate compares current files with the baseline before compression. Host history, deduplication and new remote changes affect actual transfers.

Under **Cache**, set a reserve of at least 16 decimal MB and an optional stored-baseline budget. Warnings appear at 75, 90 and 95 percent. The baseline counts stored parts per tracked path. Provider usage requests repository statistics on demand through the profile's authenticated tools for supported GitHub, GitLab and Codeberg HTTPS repositories. Availability depends on sign-in and permissions. This differs from account billing or quota. During normal sync the process reserves estimated incoming and outgoing working space per volume. Automatic retries use the existing schedule. History indexing waits during low space. Windows cannot guarantee space throughout an operation.

Choose **Review cleanup** to inspect abandoned recognized spools, hashes, history indexes, offline history or ownership-checked maintenance backups. Select one item and confirm. Hashes rebuild during sync and indexes on browsing. Clearing offline history discards offline access until a fresh download. Disabling history blocks browsing while keeping existing data. Recovery copies have their own protected controls. Optimize repacks the private Git object database and verifies it before and after. No remote pruning occurs.

**Health → Analyze branch** fetches and inspects first-parent history. Per-file totals count distinct content at that path before compression. Counts include repeat edits and names are independent across renames. The largest Git blobs of 40 MB or more are listed separately. Large histories can take time. Verify integrity for archive checks. Use Re-initialize for an explicitly reviewed local rebuild.

### All profiles, activity and appearance

Open **All profiles** from a profile window or the tray. Choose **Show** for an individual window, **Options** for its connection, or **Open folders** to open all connected folders after confirmation. The overview shows the latest recorded pass and active plans. Speeds combine the available processing and transfer rates. Byte totals describe logical changes before compression. They can differ from network traffic.

**Sync all** requests a pass for enabled workers, subject to their existing safety and scheduling rules. **Pause all** blocks future passes and lets in-flight work finish. Enter 1–10080 minutes and choose **Pause (min)** for a timed hold. **Resume all** clears only the shared hold. An individually stopped profile stays stopped. Compact mode hides the totals and extra details. The dashboard remembers its normal bounds and selection on close. Use Tab to move through controls, Alt+O, Alt+A and Alt+P for the three tabs, and Escape to hide the dashboard.

**Activity** combines up to 1,000 saved summaries and up to 1,000 in-memory file changes per profile. Filter by profile, event, local calendar day or text. File search covers sampled changes from successful passes in this session. **Show file** needs a file that still exists. **Retry sync** requests another pass for its profile. **Copy latest error** asks before placing the current failure on the clipboard, which can include paths. **Export filtered** creates a new text file with numbered profiles and event summaries only.

In **Preferences**, choose Windows, Light or Dark and a text scale from 85% to 150%. Configure tray alerts and quiet hours in local 24-hour time, including ranges across midnight. Blank or equal times disable quiet hours. Duplicate alerts of one type are limited to one every five minutes per profile. **Check for updates** contacts the public GitHub releases API on demand. To select a package, change channels or opt into checks on launch, use **Options → Updates**.

The normal ZIP and PortableApps launcher use the multi-profile dashboard. Preferences travel in `dashboard.json` in the active data directory. Account credentials remain subject to the existing host-specific sign-in rules.

### Sync issues and restart checks

Open **Options → Sync issues** for the most recent unresolved pass in this session. Close editors or wait for a copy to finish, then choose Retry selected or Retry all. Both reconcile the profile against a fresh snapshot. A selected retry invalidates its cached fingerprint. Open folder selects a known regular file where available. Export report saves category counts without file names or error messages.

An established busy file with identical baseline and remote fingerprints may be deferred in a two-way upload-only pass. Incoming changes, deletions, uncertain names and other modes block that optimization. Deferred passes remain flagged for retry. Windows hard links, junctions and symbolic links must be replaced with regular copies. File names that collide after Unicode normalization and case folding must be renamed. Use short folder roots on removable drives. Windows and Git path limits still apply.

Restarting after an interrupted pass forces a fresh scan and verifies compressed content from the private checkout before proceeding. Allow space for a compressed verification spool. If verification fails, check Storage → Integrity and recover a known good copy. No files are automatically discarded to free space.

### Portable updates and maintenance

Open **Options → Updates**. **Check now** lists up to 30 recent GitHub releases with a compatible package and SHA-256 digest, newest version first. Enable previews if desired. Save **Check on launch** for an optional GitHub check each time GitDrive starts. Saving clears skipped versions and reminder delays. Skip suppresses the selected release and Remind delays launch notifications for seven days. Quiet hours and alert settings still apply. The app does not download anything in the background.

**Download and review** verifies the exact asset length and SHA-256 from the release API. Windows PowerShell checks the application executable or installer signature. No publisher key is pinned. An unsigned build is explicitly identified. Check the release source and signer before you consent. There is no unattended installation. Keep a separate backup of your portable folder and external files. Close other instances, finish outstanding reviews and save open work before updating.

- ZIP edition stages a complete package under `GitDriveData/updates`. After confirmation, GitDrive stops workers and replaces only the program executable, tools, bundled documentation and notices. Your existing catalog, Files and GitDriveData stay in place. Relaunch GitDrive manually. Select the same release to repair tools. **Roll back** uses the most recent local program backup after checking its digest. Restoring an older build can require a matching settings backup.
- PortableApps edition downloads the matching `.paf.exe` under `Data/GitDriveData/updates`. After confirmation GitDrive exits and selects the installer in Explorer. Run it manually and choose your existing PortableApps location. For rollback, select the earlier installer from the release list. Back up Data before both operations.
- **Check tools** compares the bundle against its local SHA-256 inventory and displays bundled versions. Older releases can lack an inventory. **Review downloads** lists cached packages and incomplete downloads before removal. Rollback folders are kept separately. Use **Remove backup** to choose an earlier standalone program backup. GitDrive checks its contents again before removing it with confirmation. Use **Open update folder** to inspect them. If a replacement stopped halfway through, preserve the backup and reinstall the full ZIP before removing any pending marker.
- After moving drives, verify external paths under Portability. **Repair startup shortcut** recreates an already enabled shortcut for this location. Remove obsolete shortcuts for former locations separately. No service is installed.

**Export all** and full settings backups include dashboard appearance, quiet hours and alert selections. A full restore keeps syncing on hold pending review and turns off launch checks. Single profile transfer leaves global preferences alone. Credentials remain with their host helpers.

### Repository browser

Open **Options → Repository browser** on a paused or new profile. Select the service and verify your account. For self-hosted services supply an HTTPS origin and username. Git Credential Manager needs an API-capable credential on this computer. Filter by owner, name, access or visibility. Lists are limited to 2,000 entries. The provider may omit permission, size or activity. Select a result or create a repository in the selected personal, organization or group namespace. Public creation requires confirmation. Clearing the account selection takes effect when you resume and leaves system credentials intact.

Alternatively enter an HTTPS or SSH address or choose **Bare folder** for an existing trusted local or network bare Git server. Only use a server you control because Git can run hooks there. The path must remain available at its original location. Choose **List branches**, then **Check and use**. This downloads the branch tip into a temporary cache. Empty branches initialize on first sync. Existing profiles keep their bound folder, repository and branch. Review the folder and sync mode before starting. Read access does not guarantee push permission.

### Performance

Pause the profile and open **Options → Performance**. Automatic reduces parallel hashing to one worker on battery or non-fixed storage. Eco uses one, Balanced up to four and Maximum up to eight, per active profile. Choose the verification interval in minutes. Zero follows normal polling. Longer periods can delay detection of changes with matching metadata. The next automatic pass after the interval performs full verification. Manual Sync now forces a full check. Choose Fast, Optimal or Maximum gzip effort for new large files. The media option uses stored blocks inside gzip for common already-compressed formats. Resume to save. Statistics show the last successful scan and cumulative checkout reuse since starting this session.

For developer measurements run `./scripts/benchmark.ps1 -Files 1000 -Rename 100`. Repeat with 10000, 50000, 100000 or 200000 files, up to 10000 renames, and `-Profiles 5` or `-Profiles 10` on a volume with enough space. Use `-LargeMB 1000` through `5000` for a deterministic archive round trip. Run from a test directory on the desired volume. The harness measures local scans and optional compression, excluding network and Git operations.

### Scheduling and transfer controls

All schedules run inside GitDrive. The app must be running and the profile enabled and resumed. Windows startup remains optional. There is no background service or Task Scheduler entry.

Open Options → Schedule & limits. Choose Calendar and enter one local time per line. Use 08:00 for daily, Mon,Wed,Fri 17:30 for selected weekdays, or Sun 22:00 for a weekly job. Combine up to 100 slots. Events only runs on selected triggers or Sync now. Startup, network return and source drive return can also trigger scheduled profiles. Manual only ignores these triggers. Automatic still watches folders and polls. Use Sync & backup to set interval minutes.

Catch up missed runs checks the saved schedule timestamp when an interval or calendar profile resumes. Missed slots coalesce into one sync. The clock follows the current PC. Quiet hours accept two 24-hour times such as 22:00 and 06:00. They can span midnight. AC and unmetered requirements block new passes when Windows cannot confirm the requested conditions. These restrictions apply even to Sync now. They do not interrupt a running pass.

Pause after pass blocks new work for 15 minutes, one hour, four hours or until local midnight. Clear timer removes the hold. Cancel & pause requests cancellation of the current worker and stops automatic passes until resumed. Already published Git commits remain. Interrupted operations reconcile on the next pass. Checks for returning folders run about every 15 seconds. Wait for operations to finish before unplugging storage.

The shared queue allows 1–32 active profile syncs in the current app instance, default 4. Set limit applies immediately to future admissions. Higher priority goes first among queued profiles. Changing the limit does not interrupt existing work. Automatic retries start at the configured delay of 5–3600 seconds and back off. Manual only requires an explicit retry.

Zero means unlimited. Nonzero KiB/s limits apply separately to direct HTTPS Git operations per profile. A temporary loopback relay forwards encrypted traffic to the configured endpoint and paces both directions. Git handles certificate validation and credentials. Other hosts, redirects to different hosts, SSH and upstream proxy configurations are outside this mode. Keep both limits at zero for those connections. Limits are approximate, can burst briefly and do not cover browser sign-in, provider APIs or local disk access.

### Sync indicators and connection details

The running window, taskbar and notification area use the GitDrive cloud with a status badge. A blue circular arrow means syncing or checking storage, a green check means the last sync completed, and gray bars mean sync is paused. An amber exclamation mark means you need to review pending changes. A red cross means an error needs attention. Hover over the tray icon for a short label. Before connecting, the cloud has no badge.

The dashboard shows sync status, recent activity and the current branch. Select the local folder to open Explorer or the repository to open its web page. GitDrive strips the clone suffix and translates common SSH addresses to HTTPS. Hosts with a separate web address may require manual navigation.

Select **Set up connection** on a new profile or open **Options → Profiles & connection**. Use **Pause** before changing the polling interval. The dashboard keeps **Pause**, **Resume**, **Sync now** and **Review changes** available when applicable. Opening Options alone leaves sync running. The storage, recovery and maintenance tabs require a saved connection.

### Sync and backup

Select a profile, open **Options → Sync & backup**, choose a direction and click **Apply settings**. Apply before connecting to avoid an initial two-way pass. A new profile saves these choices when you connect. Applying to an active profile waits for its current pass to finish and restarts it. Paused profiles stay paused.

| Direction | Source and destination | Deletions |
| --- | --- | --- |
| Two-way sync | Reconcile both sides against their last shared snapshot | Deletions propagate, with safety checks and conflict copies for simultaneous edits |
| Backup only | Local folders to the storage branch | Keep branch-only files even after a local deletion |
| Download only | Storage branch to the local folder | Keep files found only on disk |
| Mirror · folder → branch | Replace the selected branch contents with the local selection | Review every replacement and deletion on the branch |
| Mirror · branch → folder | Replace the local selection with the selected branch contents | Review every local replacement and deletion |

For one-way sync, changes at the source take priority. GitDrive asks before overwriting an unexpected destination edit. Inbound passes save verified copies of displaced files under the profile’s recovery-backups directory. Allow space for these copies. Outbound passes preserve previous commits. An uninitialized source branch cannot drive an incoming pass. Switching back to two-way can bring retained files back to the other side. Enable preview before switching. In-place history restore, conflict resolution and history removal require two-way mode. You can still browse history and save copies.

**Multiple folders.** In Backup only choose **Add folder** to select existing folders. The main folder maps directly to the repository root. Additional folders use their own names, so a file under Photos appears as Photos/trip.jpg. Names must be unique and separate from the primary folder’s entries. Sources cannot overlap. Missing additional folders stop the pass. Remove them from the list before changing modes. Removing a source leaves its data on the branch. Paths under Files beside the app move with it. External paths remain absolute, so check them after moving machines.

**Timing.** Automatic uses watchers and regular scans. Every interval runs a full scan after 1 to 10,080 minutes and repeats while the profile runs. Restarting a profile restarts its timer unless catch-up is enabled. Manual only waits for **Sync now**, including after reconnecting or restarting. **Sync now** also bypasses the interval. Keep GitDrive running in the tray for scheduled passes. No Windows task or service is installed.

**Scope.** Enter one relative folder per line, such as Photos/Trips. Include patterns narrow that selection further. For example, *.jpg selects JPEG files within the chosen folders. Leave either box blank for no restriction. Patterns follow the same matching rules as [Sync safety](#sync-safety). Exclusions take precedence. Unselected files stay in place on both sides, including during mirrors. The private Git cache can still contain the entire branch.

**Preview.** Enable **Preview changes** and apply. On a changed pass, open **Review changes** to see upload, download, replacement and deletion paths. Stay paused, scan again or approve that precise set once. Changes to the scanned contents invalidate the approval. For an on-demand preview, combine this setting with Manual only and click **Sync now**.

### Sync activity and conflicts

Open **Options → Sync activity** for the current plan. Uploads, downloads and deletions appear after the repository check and local scan. The list describes the current pass, including changes held for safety review. A failed connection may prevent GitDrive from calculating a plan. The dashboard shows the file being prepared or restored, logical throughput and estimated time for that file. Git transfers a pack of objects. Its progress uses object counts, an approximate time estimate and the network rate when Git reports it. Small transfers may finish before a progress update. The retry countdown starts after a failed pass.

Search up to 1,000 per-profile events by date, status or count. **Export diagnostics** writes matching summaries to a new text file you choose. This history omits names, paths, command output and credentials. Detailed errors remain in the current dashboard session.

Open **Options → Conflicts** on the device that preserved the conflict. **Keep both** dismisses the review without changing the files. **Keep local** or **Keep remote** applies the selected side, including a deletion if explicitly confirmed. GitDrive checks the recorded contents and saves verified copies under recovery-backups before changing files. If either version has changed, inspect it manually and use **Keep both** to dismiss the old review. The next sync publishes your edits through normal safety checks. Other devices receive the preserved files through Git. Reviews are private to the originating profile.

### Interrupted sync and slow disks

GitDrive records normal sync checkpoints beside the profile baseline. If the application exits during sync, let the same profile reconnect. GitDrive fetches the branch again and scans local files before reconciling changes. It never blindly repeats a saved deletion or push. Each file replacement is guarded, but a group of changes can still be partially applied. Keep independent backups.

The local hash cache speeds up repeated scans of unchanged files. **Sync now** requests a fresh scan. Periodic full checks, watcher overflow, resume and reconnection also bypass cached fingerprints. If an editor restores the original file timestamps and Windows misses its event, detection can wait for a full scan.

Windows sleep or loss of network availability holds new passes. When Windows reports a connection again GitDrive schedules a fresh pass. A connected network may still lack access to your provider. Close an editor holding a locked file or check permissions if the warning persists. Temporary sharing violations are retried automatically.

GitDrive checks free space on the profile and folder volumes before contacting the remote, then estimates additional space from incoming and outgoing changes. Compression, Git history and concurrent disk use can change actual needs. If a warning appears, free space and select **Sync now**. Avoid manually removing private staging files. Opening a profile clears recognized disposable spools with ownership markers. Unmarked files, unusual contents, backups and visible-folder temporary files are left for inspection.

### Storage and integrity

Open **Options → Storage** on a saved connection. GitDrive finishes the active pass and pauses sync while this tab holds the profile lock. Leaving it normally resumes a previously running profile. A fresh local scan hashes included files and groups them by top-level folder. You can measure usage offline. Rescan after changes.

- **Usage** shows logical file sizes. The last synced payload counts included ordinary files and one set of compressed parts per distinct archived file. Git object storage includes current content and history within the private repository. These figures overlap and cannot predict provider billing or free space.
- **Duplicates** groups included files by length and SHA-256. Select a path to inspect the file in Explorer. Extra bytes count copies beyond the first. Hard links or compression can reduce physical savings. Review each copy yourself. Removing a synced file also removes it from the branch on the next sync.
- **Integrity** fetches the configured branch, checks Git objects, reads ordinary files and verifies every current archive, including excluded remote paths. Allow network access and staging space for the largest compressed archive. Local differences compare included files with the last sync. Branch differences compare files with their declared metadata. Ordinary edits can explain both. The result retains up to 100 example paths privately.

Monthly verification is off by default. When enabled it runs before sync while GitDrive is running, after initialization and then one calendar month after the last successful check. A failed scheduled check delays sync and retries. A failed or cancelled manual verification leaves sync paused. Inspect the error and retry before resuming. Checks preserve the previous successful report and never repair or delete files.

### Sync safety

Open **Options → Sync safety** before connecting or while syncing. Configure per-profile thresholds and exclusions. Enter one case-insensitive pattern per line. A simple name or wildcard such as *.tmp matches components anywhere. Patterns containing / match from the folder root and * can cross folders. Excluding a folder excludes its contents. Copies already present on either side stay there. Re-including a divergent file can create a conflict copy. Exclusions do not erase Git history or prevent private Git cache downloads.

GitDrive pauses before removing more than 20% of tracked paths or all of them, including incoming deletions. Renames can count as removals. It also checks for 25 extension changes per pass, 25 unusually random local overwrites in ten minutes or 1,000 MB of new/changed data in a pass after the first snapshot. These are configurable heuristics. Detection can miss attacks or flag legitimate work. Keep independent backups.

Choose **Review changes** to see pending paths. Leave sync paused to investigate, correct the files and scan again, or allow the reviewed snapshot once. Ordinary retries cannot approve it.

### History and recovery

Open **Options → History & recovery** on a connected profile. Browsing leaves the sync worker running. [Search and compare snapshots](#history-search-comparison-and-recovery-backups) using the separate browser cache. Preparing an in-place restore waits for the current pass and takes exclusive access until the tab closes. Opening History never approves pending changes. Leaving the tab normally resumes a previously running profile. A failed restore requires review before resuming.

- The **Git log** column shows each snapshot's commit subject beside the local time and short ID. Hover over the ID to see the full hash. **Find** shows the same details for the selected point in time.
- Select a snapshot and **Browse files**, then select a file and choose **File versions**. You can also enter its exact relative path. A rename starts a separate path history.
- **Recently deleted** shows files absent from the current branch and deleted in the last 30 days of available history. For older files, browse an earlier snapshot.
- **Preview** shows verified PNG, JPEG, BMP and GIF images up to 20 MB and 40 megapixels or the first 64 KiB of UTF-8 text. **Save a copy** exports the complete file to a new path outside this profile and its sync folder.
- Select a date and local time (HH:mm:ss), then **Find** for the latest snapshot at or before that time. Choose **Review snapshot restore** to restore the whole non-excluded folder, or browse to review a single file instead.
- Check every listed removal and replacement before confirming. Preparing a restore saves copies of affected existing local files in recovery-backups under the profile, even if you cancel. These copies are private, unencrypted and retained until you remove them. Snapshot restore can remove newer files. File restore leaves other pending edits alone.

Recovery uses ordinary new commits for changed remote content. A purely local repair needs no new commit. Only reachable first-parent history is available. **Remove branch history** cuts off earlier recovery points. A failed or interrupted restore can leave the branch ahead of the local folder. Check both and the private backups before resuming.

### Windows startup and portable profiles

Extract to a writable folder. GitDrive saves connections in `profiles.json` beside the executable. Private caches, baselines, locks, integrity records and recovery backups live in `GitDriveData/profiles/<id>/`. Keep this data private. GitDrive can run multiple independent sync workers in one Windows application. Open **Options → Profiles & connection** or choose **Manage profiles** from the tray.

- Select a profile in the picker above the connection form. Its name stays visible beside the other tabs. Switching profiles leaves their workers running independently. **Add profile** opens a name field in place. Enter a name or keep the suggestion, then select **Create profile**. Paste an existing URL or create a repository. **Duplicate** creates a setup draft with the same connection details and safety options. Choose a separate folder and confirm the connection before syncing.
- **Rename** changes the display name. The connection form always belongs to the selected profile. Pause to change the username or polling interval and resume to save. The folder, repository and branch stay bound to the baseline. **Remove** requires a paused profile and leaves its files, private directory and remote history intact.
- Use **Dashboard**, **Open folder**, **Sync now** and **Pause** or **Resume** for the selected profile. The shared tray icon prioritizes errors, reviews, transfers, pauses and successful syncs in that order. Select **Separate tray icons** for one icon per profile. Closing a window leaves sync running. **Quit all profiles** exits the application.
- **Options → Windows startup → Start at Windows sign-in** applies to the selected profile. One Windows Startup shortcut starts the package in the background. Only opted-in profiles sync at sign-in. A normal foreground launch resumes connected profiles, except imports awaiting review. Clear all startup choices before moving the package and select them again at the new location.

#### Transfer portable profiles

Use **Options → Portability → Import profiles** with a GitDrive profile export. Review each imported connection before resuming. Starting with 2.0, single-profile settings files and custom profile directories are unsupported. Disable any old startup shortcuts and quit the old copy before configuring a new profile. Existing portable catalogs continue to work.

#### Move or upgrade

Quit all profiles first. Back up the entire package before replacing program files. Preserve `profiles.json`, `GitDriveData/` and `Files/` together. Choose or type a folder such as `Files/Personal` to store its path relative to the executable. Folders under `Files/` use this mode automatically. They follow the package when its drive letter changes. External or imported folders retain absolute paths and must still exist. Choose a fresh profile to use a different folder. OS credentials and Windows shortcuts are machine-specific. Expect to sign in again after moving. The package data location must be writable.

### Create a repository in GitDrive

1. Extract and open the complete Windows package. Both official provider tools are included and selected automatically.
2. Choose **Options → Profiles & connection → Create a repository…**, select GitHub, GitLab or Codeberg, and choose **Sign in with your browser**. Authorize the official provider application. For GitHub, GitDrive opens the device authorization page and displays a selectable one-time code; use **Open sign-in page** if the browser did not open.
3. Check the displayed account, enter a repository name and choose the local folder. **Private repository is checked by default.** Unchecking it explicitly requests public visibility. Existing files in the chosen folder will be uploaded.
4. Choose **Create and connect**. GitDrive creates an empty repository in your personal account, verifies its owner, clone URL and visibility, saves the connection, and starts syncing its `gitdrive` branch automatically. No README/license/template is inserted by the creation step.

From a connected window, **Create a repository** opens a new independent profile. The original connection keeps running. Choose separate, non-overlapping sync folders.

The quick creation flow supports personal accounts on **github.com**, **gitlab.com** and **codeberg.org**. For organizations, groups and self-hosted onboarding use **Repository browser**. Names use a restricted 1–63-character letters/digits/hyphens subset. Duplicate names, denied permissions and uncertain responses show an error; GitDrive never silently connects an existing repository or automatically retries creation. Check the provider website before retrying an interrupted operation. A repository that was created successfully is retained if connection setup later fails, and its URL/profile path is shown for recovery.

**Codeberg** uses bundled Git Credential Manager for [Forgejo browser authorization](https://forgejo.org/docs/v17.0/user/authentication/oauth2-provider/). This grants broad account permissions. GitDrive uses the access credential in memory for account verification and repository creation. See [Codeberg’s usage guidance](https://docs.codeberg.org/getting-started/faq/) before connecting. Codeberg serves free software contributors, generally allows 100 MB of private content and asks users to request more space in advance. Avoid general media backups.

Provider tools handle OAuth and keep credentials in the OS store. GitDrive scopes their configuration to `provider-auth/` under the profile, uses their Git credential helper for subsequent HTTPS synchronization and does not change your normal global Git configuration. It rejects/removes plaintext token fallback in its own known CLI config files, then asks you to repair the Windows credential store. Passwords/tokens never go into GitDrive settings or activity messages. See [GitHub browser authentication](https://cli.github.com/manual/gh_auth_login) and [GitLab authentication](https://docs.gitlab.com/cli/authentication/).

### Connect an existing repository

1. Create a repository on your preferred Git host if needed. Leave the `gitdrive` branch empty, or use an existing protocol-v2 GitDrive storage branch. Keep application source code on a different branch or repository.
2. Open `GitDrive.Desktop.exe` and select **Set up connection**. Enter the remote, storage branch and local folder. If you have multiple Git accounts, enter the **Git account username** that has access to this repository. It can differ from the repository owner or organization name.
3. For HTTPS on github.com, choose **Sign in to GitHub…** and complete browser sign-in with that account, then choose **Connect and start**. For HTTPS on codeberg.org, use **Sign in to Codeberg…** to select the browser account. Other hosts and SSH use your existing Git credential tools or SSH agent. Background sync does not open credential prompts. GitDrive never asks you to paste a token into its settings. See [GitHub's GCM setup](https://docs.github.com/en/get-started/git-basics/caching-your-github-credentials-in-git).
4. Add, change or remove files in the folder. Changes are batched, committed and pushed automatically. Other devices using the same storage branch download changes on their next pass.
5. Closing the window keeps the application in the tray. Choose **Quit all profiles** in its tray menu to exit. Open the window to pause or resume syncing.

An initial folder can contain files; they will be uploaded. If an initial remote has different content under the same name, both versions are preserved. Edits made offline remain in the local folder and are synchronized when the remote is reachable again. Local offline commits are not queued independently of a successful remote refresh in this version.

Launch the portable app in the background or with synchronization paused.

```powershell
.\GitDrive.Desktop.exe --background
.\GitDrive.Desktop.exe --no-start
```

`--background` starts opted-in portable profiles in the tray. `--no-start` opens profiles without starting synchronization.

For connections using existing Git credentials, the account username can be changed without creating a new profile. Pause, enter the account with access, sign in, and resume. Account selection is scoped to the private GitDrive checkout through `credential.username`; other repositories' Git settings are not changed. Created repositories use their profile's provider CLI account instead; the sign-in action reauthorizes that provider and updates the verified username. A sign-in started while syncing first pauses the worker and resumes it on successful sign-in; sign-in while paused leaves syncing paused until you resume.

### Access denied under staging

A Windows access error under a private staging/cache- directory can mean a temporary file lock. GitDrive retries brief conflicts when moving cache objects. A busy discarded temporary directory may remain on disk. A persistent failure installing verified content still stops the pass. Check available disk space and write permissions, close programs holding that profile directory open and retry sync. Use **Storage → Integrity** to check the branch if concerned. This staging error alone does not establish Git corruption or require a history reset.

### Private Git index is locked

An interrupted Git operation can leave a file named index.lock inside GitDrive's private repository. Let the current operation finish. GitDrive checks again at the next sync. You can also use **Sync now** after 30 seconds.

On Windows, GitDrive can set aside an abandoned index lock under a unique index.lock.orphan- name in the same private .git directory. It requires the profile lease, matching cache ownership, an old enough lock, no open reader or writer and no Git process that might have written the lock. A long-running Git process in another repository can delay recovery. If the warning persists, finish other Git operations normally and retry. Never remove a lock from a working repository by hand. This error does not require removing history.

### GitHub says “Repository not found”

GitHub returns this response both for missing repositories and for accounts without access. Seeing the repository in a browser does not prove that native Git is using that browser's account. See [GitHub's troubleshooting guide](https://docs.github.com/en/repositories/creating-and-managing-repositories/troubleshooting-cloning-errors#error-repository-not-found).

For a profile created through the new-repository wizard, use its in-app sign-in action to reauthorize the provider CLI account. The GCM commands below apply to connections using existing Git credentials.

Pause GitDrive, set the account username, choose **Sign in to GitHub…**, and resume. To check access from a terminal without pushing:

```powershell
git credential-manager github login --username your-account --browser --force
git -c credential.username=your-account ls-remote --heads https://github.com/OWNER/REPOSITORY.git
```

If the browser does not open, replace `--browser` with `--device --no-ui` in the login command. GCM prints a one-time code to enter at GitHub's device authorization page. Run that command in your normal interactive terminal; background-sync prompt restrictions must not be applied to this explicit device login.

An empty successful `ls-remote` result is valid for an empty repository. Git's `user.name` and `user.email` select commit attribution; they do not choose the login account. If access still fails, verify repository permissions and any organization authorization requirements.

## Repository tools

After saving a connection, open **Options** and select **Re-initialize** or **Remove history**. Selecting a tab only displays instructions. Both actions stop the worker and acquire the exclusive profile lease before changing private state.

- **Re-initialize** archives the owned private Git cache, baseline and staging directory under `GitDriveData\profiles\<profile-id>\maintenance-backups\<id>`, then reconnects and starts normal synchronization. It keeps settings, profile identity and the complete local folder. Re-initialization itself does not change remote history; the subsequent normal sync can publish current local files. Backups are retained for manual recovery and consume disk space. Re-initialization is not a way to rebind a profile or read unsupported remote formats.
- **Review history removal...** prepares the reconciled current snapshot, including unsynced local files and conflict copies, without pushing. Review the repository, branch, file/conflict counts and commit count, then type the exact branch name. Confirmation replaces only that storage branch with one parentless commit. Other branches and tags remain. If the branch or local files change during review, prepare a new preview; branch protections may reject the operation. Successful completion resumes sync only if it was previously running. Coordinate other devices and reconnect them before further edits.

A missing storage branch or an existing commit with an empty file tree is initialized from current local files, ignoring an obsolete baseline. This is different from a valid GitDrive manifest with zero files, which represents intentional deletions. A nonempty unsupported remote tree is still rejected.

History removal changes branch ancestry; it does not guarantee permanent deletion or immediate quota reduction. Other branches/tags, forks, clones, hosting caches and local maintenance backups can retain old versions. Future changes create history again. See [GitHub's history-removal limitations](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository). The guarded update uses Git's [explicit expected-head force-with-lease](https://git-scm.com/docs/git-push).

## Large files

| Original file size | Repository representation | Visible folder |
| --- | --- | --- |
| Up to and including 80,000,000 bytes | Ordinary file at its original path | Original file |
| Above 80,000,000 bytes | One gzip stream, split into parts of at most 50,000,000 bytes under `.gitdrive/archives/<sha256>/content.gitdrive.gz.000001` | Original file |

MB means decimal bytes. Compression happens **before** splitting. Already-compressed and random files may grow slightly, but the stored part size still stays within 50 MB. Parts form one gzip stream when concatenated in numeric order; they are not individually extractable archives. The app restores the complete file automatically and checks stored-part and original-file SHA-256 values.

## Use the files without GitDrive

```text
Documents/report.docx
Photos/photo.jpg
.gitdrive/manifest.json
.gitdrive/RECOVERY.md
.gitdrive/restore.ps1
.gitdrive/archives/<original-sha256>/content.gitdrive.gz.000001
.gitdrive/archives/<original-sha256>/content.gitdrive.gz.000002
```

Clone/download the branch and open ordinary files directly. Normal Git adds, edits and deletes up to 80 MB are picked up by GitDrive on its next sync. User `.gitignore` and `.gitattributes` files can be stored, but do not prevent GitDrive from storing the exact file bytes. External Git clients retain their normal newline/filter behavior.

For large files, the repository itself includes instructions and a standalone PowerShell recovery script. It does not need the GitDrive app or .NET 10; Windows PowerShell 5.1 is sufficient:

```powershell
powershell.exe -NoProfile -File .gitdrive/restore.ps1 -Destination C:\RecoveredGitDrive
```

Choose an empty destination outside the repository. The script copies normal files, joins/decompresses large files and verifies checksums without overwriting existing output. `.gitdrive/RECOVERY.md` also explains manual recovery using ordinary concatenation and gzip tools. The top-level `.gitdrive` name is reserved for metadata; archive parts never appear in the visible synced folder.

Splitting does not remove hosting quotas. Git retains historical binary content after edits and deletions, and large pushes can still be rejected. Check your provider's [GitHub repository limits](https://docs.github.com/en/repositories/creating-and-managing-repositories/repository-limits) or [GitLab storage limits](https://docs.gitlab.com/user/storage_usage_quotas/). GitDrive does not use Git LFS, bypass provider quotas or automatically rewrite history.

## Build and verify

Starting with 2.2.1, both publish scripts enable .NET single-file compression for the self-contained Windows x64 desktop app. The ZIP and PortableApps installer each have a sibling `*-sizes.csv` listing relative paths and byte counts in descending size order. The check includes every installed file, warns above 90,000,000 bytes and stops publishing at 100,000,000 bytes. Download containers are measured separately. Run `scripts/test-bundle.ps1` on each archive to recheck the extracted files and exercise the app without system tools.

Install the [.NET 10 x64 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Git for Windows. No third-party NuGet packages are needed for the source projects. `global.json` selects .NET 10.0.405 or a later installed .NET 10 feature band.

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\publish.ps1
```

To publish without overwriting an executable that is currently running, use `scripts/publish.ps1 -OutputDirectory artifacts/v2.2.1/win-x64`. Quit the old application from its tray menu before opening a new build for the same profile. Publishing downloads checksum-pinned official tool archives into ignored `.tools/tool-downloads`, preserves the complete distributions/notices under `tools/`, and produces `GitDrive-2.2.1-win-x64.zip` beside the output directory. Repeat publishes reuse verified downloads; `-SkipArchive` skips only ZIP creation during local development.

Run `scripts/test-bundle.ps1 -ArchivePath artifacts/v2.2.1/GitDrive-2.2.1-win-x64.zip` after publishing (or use `-PackageDirectory artifacts/v2.2.1/win-x64` for an already-extracted tree). It relocates the package into a path containing spaces/non-ASCII text, strips system tools from child PATH, checks native versions/GCM/CLI helpers and shell resolution, performs isolated local synchronization, renders the UI and rejects an executable copied without its tools. No user profile or hosted account is used. The packaged `--verify-tools <report.json>` command runs the same offline native/local-sync diagnostic without a window. Diagnostic files remain under the supplied report directory for inspection.

Each completed change set updates [CHANGELOG.md](../CHANGELOG.md), increments the version in `Directory.Build.props`, runs appropriate validation, and is committed to Git. Use PATCH for compatible fixes/refinements/maintenance, MINOR for compatible features, and MAJOR for breaking changes. The desktop reads its version from assembly metadata. Immediately after a version change, create an annotated local tag using the exact version, such as 1.6.0. The complete workflow is recorded in [AGENTS.md](../AGENTS.md).

The scripts also recognize an SDK installed in `.tools/dotnet-<global.json version>` or `.tools/dotnet`. Publishing restores the official Windows runtime packages and needs network access the first time. `test.ps1` runs a dependency-free executable test suite, rather than `dotnet test`. Tests use disposable local bare repositories and actual 80 MB files; they never access a hosting account. A UI smoke render is available with `GitDrive.Desktop.exe --smoke-test <absolute-output.png>`; it does not start synchronization.

## Design and reproduction

The executable, window/taskbar, tray and dashboard share a custom blue cloud-and-Git mark. Its editable master is `src/GitDrive.Desktop/Assets/GitDrive.svg`. The committed ICO includes 16, 20, 24, 32, 48, 64, 128 and 256 pixel frames with alpha transparency; the PNG is the initial dashboard image before the runtime status icon loads. After editing the SVG, regenerate both Windows assets without external packages:

```powershell
powershell.exe -NoProfile -STA -File scripts/build-icons.ps1
```

The generator also writes `artifacts/icons/icon-preview.png` to inspect exact-size frames on light and dark backgrounds. Icons are embedded into the executable/resources, so no loose icon files are required beside the portable app.

Start with [the regeneration specification](REGENERATE.md), then read [the architecture](ARCHITECTURE.md), [the storage protocol](STORAGE_FORMAT.md), [the implementation decisions](DECISIONS.md), [the validation record](VALIDATION.md) and [the roadmap](ROADMAP.md). Future contributors must keep those files aligned with behavior. Repository working instructions are in [AGENTS.md](../AGENTS.md).

Only file contents and paths are synchronized. Empty directories, timestamps, ACLs, NTFS alternate streams, symlinks, junctions and cloud placeholders are outside format v2. Locked, unreadable, unsupported or ambiguous paths stop the pass and show an error instead of being treated as deletions. The sync folder must be a separate local folder, outside other cloud providers and the private cache. File names must be compatible with Windows. Case-only renames and file/directory conflicts can require manual resolution.

Confidentiality depends on repository access and the transport. Readable profiles store plaintext. For encrypted profiles see the encryption instructions below. SHA-256 is used for integrity and content identity, not secrecy. Deleting a file from GitDrive removes it from the latest snapshot; past Git commits still contain it.

License: [GNU GPL v3](../LICENSE), preserving the repository's existing license.

### Source checkout tagging

The scripts/post-commit hook runs after each source commit in this checkout. Git does not copy installed hooks when cloning. In a new clone with the default hooks directory and no existing post-commit hook, run the following in Git Bash from the repository root.

~~~sh
cp -n scripts/post-commit .git/hooks/post-commit
chmod +x .git/hooks/post-commit
~~~

With an existing hook, integrate the script into that workflow or run it manually using **sh scripts/post-commit** immediately after a release commit. Verify the tag resolves to that commit. Hooks cannot undo the commit on failure. Tags stay local until explicitly pushed. This workflow is independent of synced storage repositories.

## Encrypted repositories

In a new profile open Options → Encryption before connecting. Enter and repeat a long unique passphrase, choose Create key and use Back up key to save a separate .age file offline. Use an empty private repository. To join from a second computer, enter the passphrase and import the protected backup before starting. Windows session lock and exit clear the active identity. After restarting, unlock then resume. A settings export alone cannot recover a lost key.

Encryption covers the Git payload. Local files, profile metadata, recovery backups, temporary working files and exports can be read locally. Protect the entire portable drive. A crash may leave staging files until the next session. Git still reveals sizes, timing, commit authors, object reuse and history. Anyone with write access and a public recipient can substitute data. Verify the source and commit independently. Encryption cannot prevent rollback, deletion or a compromised computer.

For standalone recovery check out the desired storage commit into an independent clone. Run the trusted package helper in a terminal and enter your passphrase when prompted.

    tools\gitdrive-age.exe restore C:\snapshot D:\backup.age C:\new-folder

Append a file or directory path using forward slashes to limit recovery. Use a fresh destination. If verification fails, discard partial output. Keep a second copy of both the repository and protected key.

### Keys and recovery in 2.2

1. On a new profile create or import a key. Write down the passphrase separately. Choose Back up key and save to a separate drive outside all sync folders and GitDriveData. Re-enter the backup passphrase, choose Verify backup and select that copy. The app tests a fresh encrypted challenge before allowing an initial encrypted connection. Repeat this check if you restart before connecting.
2. For independent device keys create one protected identity per device. On each device paste all the other public age1 keys under Authorized devices, one per line. Verify the complete list with the owners over a trusted channel. Each device must use the same set of up to 32 keys. Connect one device first, then the others. Each also needs Git access. Only public keys go into profile settings. Keep the matching identity.age separate from exported settings. The ZIP stores it under GitDriveData/profiles/<profile-id>. PortableApps uses Data/GitDriveData/profiles/<profile-id>.
3. Pause sync to test recovery again or change your passphrase. Enter and repeat the new passphrase, then choose Change passphrase. Save and test a new backup. Older protected copies still work with their original passphrases. For the current app session you can enable lock after 15 minutes of Windows inactivity.
4. To change protection or rotate devices, finish syncing on all computers, pause the source and verify the source folder has everything you want. Create a separate destination profile. Set the address of an empty private repository, a branch and a new local folder that does not exist. Select the destination keys, or leave it readable only if you intend to expose all files to repository readers. Under Encryption choose Review folder copy, select the source, then review the destination, file count, sample paths and protection before confirming. This copies the visible folder independently of profile filters. Review sensitive and excluded files first. Allow room for staging and a new copy. No history or other backup roots are copied.
5. The app checks the uploaded snapshot using an independent checkout and verifies the new folder before connecting. Inspect the result before resuming. Failure after upload can leave remote or local files. Inspect them before retrying. Keep the original until you have a separate tested backup. Remove former users from the Git host and stop using the old branch. A rotated key cannot revoke old copies or erase plaintext already in history. If a key has been shared, generate fresh keys for every holder who will retain access.
