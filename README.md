<p align="center"><img src="site/assets/gitdrive.svg" width="72" alt=""></p>

<h1 align="center">GitDrive</h1>
<p align="center">Sync a Windows folder through a Git repository you control.</p>
<p align="center"><strong>Windows x64</strong> · Portable preview 2.2.0 · GPL-3.0</p>
<p align="center"><a href="https://github.com/myTselectionPublic/GitDrive/releases">Releases</a> · <a href="#get-started">Get started</a> · <a href="docs/GUIDE.md">User guide</a> · <a href="CHANGELOG.md">What changed</a></p>

Save a file in Explorer and GitDrive commits and pushes the change. Edit it on another computer or on the Git host, and GitDrive pulls the update. If both copies change, GitDrive keeps both.

[![GitDrive showing the sync status and connection for a sample Windows folder](site/assets/overview.png)](site/assets/overview.png)

**Looking for a macOS alternative?** [GitDrive for macOS](https://github.com/deeeeone/gitdrive) is an independent, unaffiliated project. It supports Git LFS, while this Windows app compresses files larger than 80 MB into split gzip archives. The two apps may not be fully compatible, so we recommend using separate repositories.

## Choose a Windows x64 download

Both preview packages are unsigned. Back up your portable data and exit GitDrive before upgrading. See [Portable updates](docs/GUIDE.md#portable-updates-and-maintenance) for installation and rollback instructions.

[Release notes and SHA-256 checksums](https://github.com/myTselectionPublic/GitDrive/releases/tag/2.2.0)

| Package | How to run |
| --- | --- |
| [Standalone ZIP](https://github.com/myTselectionPublic/GitDrive/releases/download/2.2.0/GitDrive-2.2.0-win-x64.zip) | Extract GitDrive-2.2.0-win-x64.zip and launch GitDrive.Desktop.exe. |
| [PortableApps package](https://github.com/myTselectionPublic/GitDrive/releases/download/2.2.0/GitDrivePortable_2.2.0_English.paf.exe) | Choose GitDrivePortable_2.2.0_English.paf.exe in the platform’s **Apps → Install a New App** menu or run the installer directly. Launch GitDrive Portable. |

[PortableApps layout, upgrades and local builds](docs/GUIDE.md#portableapps)

## Get started

1. **Get the portable app.** Look for `GitDrive-2.2.0-win-x64.zip` in [Releases](https://github.com/myTselectionPublic/GitDrive/releases). If a package is unavailable, [build it locally](#build-from-source). Extract the entire ZIP and run `GitDrive.Desktop.exe`. Keep the bundled `tools` folder alongside it.
2. **Choose a repository.** Select **Set up connection**. Create a private personal repository on GitHub, GitLab or Codeberg with browser sign-in, or connect an existing HTTPS or SSH remote. Use an empty `gitdrive` branch or one already using [storage format v2](docs/STORAGE_FORMAT.md).
3. **Choose a local folder.** Start with test files. GitDrive uploads existing contents and downloads remote files. Close the window to keep syncing in the tray.

**Standalone ZIP.** Keep `profiles.json`, `GitDriveData/` and `Files/` beside the executable when upgrading or moving. Credentials stay in Windows. [Startup and profile options](docs/GUIDE.md#windows-startup-and-portable-profiles)

## Move profiles and schedule sync

Use **Options → Portability** to back up or export profiles and inspect external folders. Imported connections start paused. Under **Schedule & limits**, choose daily or weekly slots, event triggers, quiet hours and transfer limits. Keep GitDrive running for scheduled passes. [Scheduling guide](docs/GUIDE.md#scheduling-and-transfer-controls)

| [![Portable profile settings](site/assets/portability.png)](site/assets/portability.png) | [![Calendar, triggers and limits](site/assets/schedule.png)](site/assets/schedule.png) |
| --- | --- |
| **Portability** · Check locations and transfer profiles. | **Schedule & limits** · Control when transfers run. |

## Choose a sync direction

Open **Options → Sync & backup** for each profile. Two-way sync is the default. **Backup only** uploads from one or more existing folders and keeps files deleted locally on the branch. **Download only** keeps local extras. A **mirror** makes one destination match its source and asks before deleting or replacing files.

Choose automatic, interval or manual runs. Select folders, include patterns and preview changes before approval. [Read the mode guide](docs/GUIDE.md#sync-and-backup)

[![Scheduled backup with a second folder and preview enabled](site/assets/sync-options.png)](site/assets/sync-options.png)

## All profiles

Open **All profiles** from a profile window or the tray to check transfers, pause or sync the group, filter recent events and adjust themes and notifications. [Dashboard guide](docs/GUIDE.md#all-profiles-activity-and-appearance) · [Dark view](site/assets/dashboard-dark.png)

![GitDrive dashboard with Personal and Work profiles](site/assets/dashboard.png)

## Storage and repository health

Compare local usage across profiles, inspect growth and review caches under **Options → Storage**. Set a free-space reserve and check repository health before optimizing the private Git cache. [Storage guide](docs/GUIDE.md#storage-capacity-and-repository-health)

[![Breakdown of local storage and offline history](site/assets/capacity.png)](site/assets/capacity.png)

## Safe removal and troubleshooting

Use **Sync all and exit** for a final pass on running profiles or **Prepare for safe removal** to finish or cancel active transfers. Wait for GitDrive to exit, then use Windows Eject. **Options → Diagnostics** checks access and lets you export a sanitized report. [Safe removal and diagnostics](docs/GUIDE.md#safe-removal-and-diagnostics)

## Follow a sync

**Options → Sync activity** shows the planned file changes and searchable event history. The dashboard shows file progress, Git transfer estimates and retry timing. Review preserved versions under **Options → Conflicts**. [Activity, diagnostics and conflict choices](docs/GUIDE.md#sync-activity-and-conflicts)

GitDrive reuses verified file hashes, checks disk space and retries temporary locks. If a pass is interrupted, the next sync checks the branch and local folder again. [Recovery and disk space](docs/GUIDE.md#interrupted-sync-and-slow-disks)

## Multiple profiles

Open **Options → Profiles & connection** and choose a profile to see its repository, folder and sync status. Add, rename or duplicate profiles there. Use **Options → Portability** to transfer saved profiles. One tray icon summarizes all profiles. Select **Separate tray icons** for individual indicators.

**Upgrading to 2.0?** Existing portable profiles continue to work. Quit the old copy before upgrading. Standalone profile directories and their startup shortcuts are no longer supported. Keep backups of your files and old settings.

[![Choose a profile and edit its connection in Options](site/assets/profiles.png)](site/assets/profiles.png)

> [!IMPORTANT]
> Two-way sync propagates deletions. Keep an independent backup. Access depends on your Git host and repository permissions. Readable storage is the default. For client-side encryption, open **Options → Encryption** before connecting a new profile and verify a separate protected key backup. Use **Review folder copy** to convert existing files into a fresh repository or rotate authorized devices. Local files and profile data remain readable. See [encrypted recovery](docs/GUIDE.md#encrypted-repositories).

## Inside the app

The tray icon shows sync progress, completion, pause, pending review or an error. Hover for details. Use the dashboard links to open the local folder or repository. **Options** groups connection settings, storage, recovery, sync safety, Windows startup, profiles and repository maintenance in one window.

| [![Browse repositories and check a storage branch](site/assets/browser.png)](site/assets/browser.png) | [![Performance presets and scan statistics](site/assets/performance.png)](site/assets/performance.png) |
| --- | --- |
| **Repository browser** · Verify your account, choose a namespace and check the storage branch. | **Performance** · Review scan statistics and adjust hashing, verification and compression. |

| [![Create a private repository with browser sign-in](site/assets/setup.png)](site/assets/setup.png) | [![Configure safety thresholds and excluded paths](site/assets/safety.png)](site/assets/safety.png) |
| --- | --- |
| **Create a repository** · Verify the account and folder before uploading. | **Sync safety** · Exclude paths and review unusual changes before they propagate. |

[![History and recovery showing snapshot timestamps, commit IDs and Git log subjects](site/assets/recovery.png)](site/assets/recovery.png)

**Options → History & recovery** supports offline browsing after a successful history fetch. Search by file, author, message or date. Compare two snapshots, preview images or text, export a snapshot or restore selected files. **Recovery backups** lets you protect or review local copies before cleanup. A restore that changes remote contents creates a new commit. Recovery depends on available branch history. [Recovery guide](docs/GUIDE.md#history-and-recovery)

| [![Connection diagnostics](site/assets/diagnostics.png)](site/assets/diagnostics.png) | [![Local recovery backups](site/assets/backups.png)](site/assets/backups.png) |
| --- | --- |
| **Diagnostics** · Check the saved profile and export a report. | **Recovery backups** · Protect selected copies and preview cleanup. |

*Screenshots show the Windows app with sample data. Select an image for full size.*

## Where is my space going?

Open **Options → Storage** to see folder sizes, the last synced payload, archive savings and private cache usage. Find identical files and inspect them in Explorer. GitDrive never deletes duplicates automatically. Run a [storage integrity check](docs/GUIDE.md#storage-and-integrity) on demand or enable monthly checks.

[![Storage usage by folder and private cache size](site/assets/storage.png)](site/assets/storage.png)

## Can I read the files without GitDrive?

For encrypted profiles, use a protected key backup and the [standalone recovery tool](docs/GUIDE.md#encrypted-repositories). [View the key management screen](https://mytselectionpublic.github.io/GitDrive/assets/key-management.png).

For readable profiles, files up to and including **80 MB** keep their original paths in Git. Larger files appear whole in Explorer. GitDrive compresses them with gzip and stores parts of at most **50 MB** under `.gitdrive/archives/`. The branch includes [standalone recovery instructions](src/GitDrive.Infrastructure/Recovery/RECOVERY.md) and a PowerShell script.

Allow disk space for the full folder, Git cache and history. Hosting quotas still apply. Review [Codeberg’s usage guidance](https://docs.codeberg.org/getting-started/faq/) before choosing it for private content.

## Build from source

On Windows x64, install Git for Windows and the .NET 10 SDK specified in [global.json](global.json). Run from the repository root in PowerShell.

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\publish.ps1 -OutputDirectory artifacts/v2.2.0/win-x64
```

Building the age helper requires Go 1.27.5. The ZIP appears in `artifacts/v2.2.0/`. It includes .NET, Git, Git Credential Manager, OpenSSH and both provider CLIs. [Build and verification details](docs/GUIDE.md#build-and-verify)

## Project documentation

[Architecture](docs/ARCHITECTURE.md) · [Roadmap](docs/ROADMAP.md) · [Validation](docs/VALIDATION.md) · [Regeneration spec](docs/REGENERATE.md) · [GitHub Pages](docs/PAGES.md) · [License](LICENSE) · [Third-party notices](docs/THIRD_PARTY.md)
