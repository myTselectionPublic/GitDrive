<p align="center"><img src="site/assets/gitdrive.svg" width="72" alt=""></p>

<h1 align="center">GitDrive</h1>
<p align="center">Sync a Windows folder through a Git repository you control.</p>
<p align="center"><strong>Windows x64</strong> · Portable preview 2.3.0 · GPL-3.0</p>
<p align="center"><a href="https://github.com/myTselectionPublic/GitDrive/releases">Releases</a> · <a href="#get-started">Get started</a> · <a href="#encryption-and-recovery">Encryption and recovery</a> · <a href="docs/GUIDE.md">User guide</a> · <a href="CHANGELOG.md">What changed</a></p>

Save a file in Explorer and GitDrive commits and pushes the change. In two-way sync, GitDrive pulls changes from other computers and keeps both copies if you edit the same file on two devices. Your local folder always contains complete files.

**New in 2.3.0** · Follow **Profiles → Encryption → Connection** in Options. Choose whether Git can show your files before creating or connecting a repository.

**Portable packages** · Both editions keep each installed file below 100 MB. The desktop executable is 75.90 MB. The complete ZIP is 169.34 MB and the PortableApps installer is 131.04 MB.

**New in 2.1 and 2.2** · Choose [client-side encryption](#encryption-and-recovery) for a new profile, verify a key backup, authorize multiple devices and recover files from a clone without installing GitDrive.

[![GitDrive showing the sync status and connection for a sample Windows folder](site/assets/overview.png)](site/assets/overview.png)

**Looking for a macOS alternative?** [GitDrive for macOS](https://github.com/deeeeone/gitdrive) is an independent, unaffiliated project. It supports Git LFS, while this Windows app compresses files larger than 80 MB into split gzip archives. The two apps may not be fully compatible, so we recommend using separate repositories.

## Choose a Windows x64 download

Both packages include .NET, Git, Git Credential Manager, OpenSSH, the GitHub and GitLab CLIs and the standalone age recovery tool. Both preview packages are unsigned. Back up your portable data and exit GitDrive before upgrading. See [Portable updates](docs/GUIDE.md#portable-updates-and-maintenance) for installation and rollback instructions.

[Published 2.3.0 release notes and SHA-256 checksums](https://github.com/myTselectionPublic/GitDrive/releases/tag/2.3.0)

| Package | How to run |
| --- | --- |
| [Standalone ZIP](https://github.com/myTselectionPublic/GitDrive/releases/download/2.3.0/GitDrive-2.3.0-win-x64.zip) | Extract GitDrive-2.3.0-win-x64.zip and launch GitDrive.Desktop.exe. |
| [PortableApps package](https://github.com/myTselectionPublic/GitDrive/releases/download/2.3.0/GitDrivePortable_2.3.0_English.paf.exe) | Choose GitDrivePortable_2.3.0_English.paf.exe in the platform’s **Apps → Install a New App** menu or run the installer directly. Launch GitDrive Portable. |

[PortableApps layout, upgrades and local builds](docs/GUIDE.md#portableapps)

## Get started

1. **Launch GitDrive.** Use either package above. Keep the bundled `tools` folder beside the executable.
2. **Choose protection.** Select or add a profile under **Options → Profiles**. On **Encryption**, choose **Set up encryption** and [verify your key backup](#encryption-and-recovery), or choose **Continue without encryption** to keep files readable by repository users.
3. **Choose a repository.** Open **Options → Connection**. Create a private repository on GitHub, GitLab or Codeberg with browser sign-in, or connect an existing HTTPS or SSH remote. Use an empty `gitdrive` branch or one that matches your profile’s [storage format](docs/STORAGE_FORMAT.md).
4. **Choose a local folder and start syncing.** Try a few test files first. Closing the window keeps GitDrive running in the tray.

> [!IMPORTANT]
> Two-way sync propagates deletions. Keep independent backups of your files. For encrypted profiles, keep a separate copy of the protected key and store its passphrase separately.

## Encryption and recovery

| Storage choice | What repository readers see |
| --- | --- |
| **Readable** | Original paths and ordinary files up to 80 MB. Larger files use split gzip archives. |
| **Encrypted** (age) | Encrypted file contents and manifest with opaque paths. Sizes, commit authors and timing remain visible. |

Encryption protects the repository. Local files, profile metadata and recovery backups remain readable even when sync is locked. Protect the portable drive itself.

### Set up an encrypted profile

[![Choose encrypted or readable storage before connecting](site/assets/encryption.png)](site/assets/encryption.png)

1. Select **Set up encryption** under **Options → Encryption** on a new profile. Choose **Create key** with a unique passphrase, or **Import key** to use an existing protected identity.
2. Choose **Back up key** and save the `.age` file on a separate drive outside your sync folders and `GitDriveData`. Re-enter its passphrase and choose **Verify backup**. GitDrive tests the copy by decrypting a fresh challenge before the first connection.
3. For independent device identities, exchange only public `age1…` keys. Verify them with their owners and enter the other keys under **Authorized devices** on each computer. All devices need the same set of up to 32 public keys and access to the Git repository. Connect one device first, then the others.

Encrypted profiles start locked and lock when Windows locks. Unlock the profile and resume sync. You can also choose **Lock now** or enable a 15-minute Windows inactivity lock for the current session. Pause sync to **Change passphrase**, then make and verify a new backup. Older backups still work with their original passphrases.

### Convert an existing folder or rotate keys

Finish syncing and pause the source. Review the folder, including files excluded from sync. **Review folder copy** copies the visible folder independently of profile filters. In a new profile, choose protection first. In **Connection**, enter an empty repository and a new local folder, then select **Review folder copy**. GitDrive verifies a separate checkout before connecting. The original repository and history stay intact. Removing a device from the new key set cannot revoke access to earlier copies.

[Key management screen](https://mytselectionpublic.github.io/GitDrive/assets/key-management.png) · [Detailed setup and migration guide](docs/GUIDE.md#encrypted-repositories) · [Restore from a clone](#can-i-read-the-files-without-gitdrive)

## Move profiles and schedule sync

Keep `profiles.json`, `GitDriveData/` and `Files/` together when moving the ZIP edition. PortableApps keeps these under `Data/`. The protected key lives in `GitDriveData/profiles/<profile-id>/identity.age`. A settings export alone cannot unlock an encrypted repository. You may need to sign in to your Git host again on another computer.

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

Open **Options → Profiles** to select, add, rename or duplicate a profile. Choose **Open connection** to see its repository and folder. Use **Options → Portability** to transfer saved profiles. One tray icon summarizes all profiles. Select **Separate tray icons** for individual indicators.

| Manage profiles | Review protection and connect |
| --- | --- |
| [![Manage profiles in Options](site/assets/profiles.png)](site/assets/profiles.png) | [![Repository and folder settings](site/assets/connection.png)](site/assets/connection.png) |

## Inside the app

The tray icon shows sync progress, completion, pause, a locked profile, pending review or an error. Hover for details. Use the dashboard links to open the local folder or repository. The **Options** sidebar has two sections.

- **App settings** covers profiles, connections, encryption, sync rules, scheduling, safety, performance, portability, startup, updates and repository maintenance.
- **Status & monitoring** shows sync activity, issues, conflicts, storage, history and diagnostics.

[![Performance presets and scan statistics](site/assets/performance.png)](site/assets/performance.png)

| [![Create a private repository with browser sign-in](site/assets/setup.png)](site/assets/setup.png) | [![Configure safety thresholds and excluded paths](site/assets/safety.png)](site/assets/safety.png) |
| --- | --- |
| **Create a repository** · Verify the account and folder before uploading. | **Sync safety** · Exclude paths and review unusual changes before they propagate. |

[![History and recovery showing snapshot timestamps, commit IDs and Git log subjects](site/assets/recovery.png)](site/assets/recovery.png)

**Options → History & recovery** supports offline browsing after a successful history fetch. Search by file, author, message or date. Compare two snapshots, preview images or text, export a snapshot or restore selected files. GitDrive saves verified copies of affected local files before a restore. A restore that changes remote contents creates a new commit. Recovery depends on available branch history. [Recovery guide](docs/GUIDE.md#history-and-recovery)

[![Connection diagnostics](site/assets/diagnostics.png)](site/assets/diagnostics.png)

*Screenshots show the Windows app with sample data. Select an image for full size.*

## Where is my space going?

Open **Options → Storage** to see folder sizes, the last synced payload, archive savings and private cache usage. Find identical files and inspect them in Explorer. GitDrive never deletes duplicates automatically. Run a [storage integrity check](docs/GUIDE.md#storage-and-integrity) on demand or enable monthly checks.

[![Storage usage by folder and private cache size](site/assets/storage.png)](site/assets/storage.png)

## Can I read the files without GitDrive?

**Encrypted profiles** require a clone of the storage branch, an authorized key backup and its passphrase. Check out the commit you want in a separate clone. From the extracted GitDrive package, run the bundled tool with a new destination folder.

```powershell
.\tools\gitdrive-age.exe restore C:\snapshot D:\backup.age C:\restored
```

Enter the passphrase at the prompt. Append a relative path such as `Notes/Trip.md` to restore one file or `Notes` to restore a folder. See the [standalone recovery instructions](src/GitDrive.Infrastructure/Recovery/VAULT.md).

For readable profiles, files up to and including **80 MB** keep their original paths in Git. Larger files appear whole in Explorer. GitDrive compresses them with gzip and stores parts of at most **50 MB** under `.gitdrive/archives/`. The branch includes [standalone recovery instructions](src/GitDrive.Infrastructure/Recovery/RECOVERY.md) and a PowerShell script.

Allow disk space for the full folder, Git cache and history. Hosting quotas still apply. Review [Codeberg’s usage guidance](https://docs.codeberg.org/getting-started/faq/) before choosing it for private content.

## Build from source

On Windows x64, install Git for Windows, Go 1.27.5 for the age helper and the .NET 10 SDK specified in [global.json](global.json). Run from the repository root in PowerShell.

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\publish.ps1 -OutputDirectory artifacts/v2.3.0/win-x64
```

The ZIP appears in `artifacts/v2.3.0/`. [Build and verification details](docs/GUIDE.md#build-and-verify)

## Project documentation

[Architecture](docs/ARCHITECTURE.md) · [Roadmap](docs/ROADMAP.md) · [Validation](docs/VALIDATION.md) · [Regeneration spec](docs/REGENERATE.md) · [GitHub Pages](docs/PAGES.md) · [License](LICENSE) · [Third-party notices](docs/THIRD_PARTY.md)
