# Validation record

Initial implementation date: 2026-12-21. This file records actual checks, rather than planned acceptance criteria. Update the outcome table after running the supplied commands.

## Environment

- Windows x64, host-reported OS version 10.0.26300.
- Final build/test SDK: official .NET 10.0.405 in ignored `.tools/dotnet-10.0.405`, with .NET 10.0.16. SDK 10.0.100 was used for initial bootstrap; the machine initially exposed only SDK 7.0.201.
- Original system Git: 2.55.0.windows.5. The v1.3.0 regression run selected bundled MinGit 2.56.1.windows.2; packaged tools also include GCM 3.1.0, gh 2.108.0 and glab 1.140.0.
- All automated integration remotes are local, disposable bare repositories under `.tools/test-runs`. No hosting accounts are used by the automated suite. User-authorized live account diagnostics are recorded separately below.

## Version 2.0.0

Published 2.0.0 as the latest Windows release and verified remote tags 1.23.2 and 2.0.0. Both public downloads returned HTTP 200 after redirects. GitHub asset sizes and SHA-256 digests matched the files below. All 19 gallery images matched the packaged ZIP renders. Edge passed image decoding, selection, zoom and layout checks at 320, 390, 768, 1024 and 1440 pixels.

Release build passed with zero warnings. All 60 checks passed, including profile relocation, transfer, restore, missing catalog protection and concurrent workers. Reviewed the rendered Profiles screen. Rebuilt the installer separately after low disk space caused the first archive verification to fail.

Both relocated packages passed scripts/test-bundle.ps1 with restricted PATH. Each launcher rejected the retired background command with exit code 2 without creating the requested directory or a catalog. Verified portable state locations, UI renders, shortcut handling, bundled tools and isolated local synchronization. No live AppData profiles, real sign-in shortcuts or hosted repositories were used.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-2.0.0-win-x64.zip | 80EAF89F4D56F4180C0A68490248B04B50D11A57F0860B7E9DD2D42DC27EB131 |
| GitDrivePortable_2.0.0_English.paf.exe | B29737C89E044E5323B66817A45510614C6DB3C502C1C4854BEA3BB61D55CD8D |

## Version 1.23.2

Reviewed the 1.23.1 profile buttons, import handlers, storage adapter and startup paths. The app selects its portable root automatically. Both import options and explicit `--data-dir` remain implemented. The publisher guards against overwriting previous installations. Reviewed prior isolated import test results. No runtime changes or live profile imports.

## Version 1.23.1

Verified the README link against the macOS project's GitHub page and checked the Windows threshold and split gzip description against protocol v2. Cross-app synchronization remains untested.

Published 1.23.1 as the latest Windows release and verified remote tags 1.22.0, 1.23.0 and 1.23.1. Both relocated packages passed the bundled tool, local sync, UI and missing-tool tests. The release build had zero warnings. Both public download links returned HTTP 200 after redirects and GitHub asset digests matched local SHA-256 values. All 19 gallery images matched the packaged sample renders. Verified image decoding, selection, zoom links and page width in Edge at 320, 390, 768, 1024 and 1440 pixels.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.23.1-win-x64.zip | 7DD90DCD101B1E7697FB879AD82E7A790DF8FBD553948DD009B9CEC9E0863095 |
| GitDrivePortable_1.23.1_English.paf.exe | 3B3A130F180C351E5863BCDD0BC61C0658FFA3AEB0F70FE16014019F2A7AAABC |

## Version 1.23.0

- Release build passed with zero warnings. All 60 isolated checks passed using scripts/test.ps1. The first suite ran out of disk while packaging. Repeated the entire suite in isolation, rebuilt the truncated installer and added 7-Zip verification. Checked a 1,000-file scan (3.15 s cold, 0.36 s warm, 900 hits after 100 renames), a 10,000-file scan (32.18 s cold, 4.59 s warm, all files rechecked after 10,000 renames), five concurrent 1,000-file scans and an 81 MB two-part round trip. Timings reflect local load, excluding Git transport. Larger 50k–200k datasets, 1–5 GB archives, ten profiles, battery transitions and physical removable drives remain untested.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.23.0-win-x64.zip | EBA87FB154DFE6B91659D2BD4F935EE7C4534F06CE8C1CCE1C36E71F277C912F |
| GitDrivePortable_1.23.0_English.paf.exe | 2A530D800391DD7150166A0454A9B6F9FDC85F289AE5FB54FD4FA6CF224A6ACA |

## Version 1.22.0

- Release build passed with zero warnings. All 59 isolated checks passed using scripts/test.ps1. Scripted GitLab subgroup creation, identity switching, branch inspection and trusted bare Git sync passed. Repeated the PortableApps test in isolation after a timeout and disk pressure, with longer smoke time limits. Live provider sign-in, self-hosted services, network shares and physical USB migration remain unverified.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.22.0-win-x64.zip | 7C21388B025DCC77914F33CED3B6F7F711E6993094FF6665A991085B1242C708 |
| GitDrivePortable_1.22.0_English.paf.exe | 3EB8BEA3D6128D8D596C056E0DCFFF69AA4FF99CFB3B869B3414E02ED1D1F3A1 |

## Version 1.21.0

Published 1.21.0 as the latest GitHub release. Both uploaded asset digests matched the local SHA-256 values and both public download links returned HTTP 200 after redirects. Verified the remote tags for 1.20.0 and 1.21.0. All 17 gallery images matched the final smoke renders. Gallery switching, image decoding, zoom targets and page width passed in headless Edge at 320, 390, 768, 1024 and 1440 pixels.

- Release build passed with zero warnings. All 58 isolated checks passed using scripts/test.ps1. Covered release channel and package selection, rejection of tampered and unexpected downloads, restoration of preferences with launch checks disabled, rollback after an injected replacement failure, cleanup refusal for unexpected files and two-device synchronization with a relative path longer than 320 characters. A deep-folder probe found Git silently skipping paths, so the final build and tests were rerun with long paths enabled per command. Inspected Updates in a 41-image WPF smoke run.
- Staged the actual 1.21.0 ZIP. In separate isolated directories, upgraded unpacked 1.19.0 and 1.20.0 ZIPs with application processes closed, verified 341 tool files, rolled back each version, checked sample files and settings, then removed the verified rollback copy. Windows reported NotSigned for the 1.21.0 standalone executable and PortableApps installer. Release assets require explicit trust and confirmation.
- Outstanding manual checks include a live update download, replacement of an open running executable, interactive PortableApps installation and downgrade, signed-publisher scenarios, removable-drive changes, power failure during a swap and OS startup repair. No live storage remote was used.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.21.0-win-x64.zip | DA2315E24489DB1BC4B4CAA72727AD5A052E5F9BBE5A126AA10128DD9751AC0B |
| GitDrivePortable_1.21.0_English.paf.exe | FC23A632F16BD6439D5C809EBEEBC001D8D6714F80D9E45D683F429D6D7DA18E |

## Version 1.20.0

The original output directory disappeared after the first validation. The hashes below identify the replacement packages rebuilt from an isolated export of tag 1.20.0. Both replacement packages passed the tagged relocation and tool checks. The original hashes remain in the validation record at that tag.

- Release build passed with zero warnings. All 56 isolated checks passed using scripts/test.ps1. Injected exceptions after each of five persisted sync checkpoints and reopened the session. Checked Windows sharing violations, independent uploads, hard links and normalized filename collisions. The first rename test exposed deletion review and stale index spelling. Fixed both and verified case-only propagation on two devices. Reviewed the Sync issues render.
- Physical USB removal, sudden power loss, very long native paths and real disk exhaustion still need manual tests. These checks simulate faults in isolated repositories. A writer that closes between writes can still appear stable. No atomic multi-file guarantee.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.20.0-win-x64.zip | 11024F738BC80F52CB9D8B6112E2CFCF484982EE467262ADAE36880EEE2DD8D3 |
| GitDrivePortable_1.20.0_English.paf.exe | E18997C3EB39BC8163326189C17239168C2686B6B3C36BCEE2922DF975AC9B94 |

## Version 1.19.0

GitHub published 1.19.0 as the latest release. Both asset digests matched the local SHA-256 values and both public download links returned HTTP 200 after redirects. Verified both remote tags. All 15 gallery files matched the final smoke renders. Gallery switching, image decoding, zoom targets and page width passed in headless Edge at 320, 390, 768, 1024 and 1440 pixels.

- Release build passed with zero warnings. All 54 isolated checks passed using scripts/test.ps1. The new checks cover independent group and individual holds, overnight quiet hours, deduplication, preference round trips and omission of file names from saved events. Final desktop smoke checks after the UI refinements produced 39 renders and verified two stopped profiles, tray menus, group pause and resume, and session filename search. Reviewed synthetic light and dark dashboard views, filtered activity, scaled preferences and dark storage.
- Still unverified on physical removable drives and mixed-DPI displays, fresh Windows installations, live provider accounts, the public release endpoint and interactive installer upgrades. Manual keyboard, notification delivery, clipboard and Explorer checks remain. No live storage remote was used.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.19.0-win-x64.zip | 5CFA72BBD8AB257662F996D3817537DFEF0674C53149E3488C2837BE5D446F68 |
| GitDrivePortable_1.19.0_English.paf.exe | 03D813FFC1D4FBBC97D630EC25B05FF7AD0FDAD849F9FADC1D25DB0036D30549 |

## Version 1.18.0

- Release build passed with zero warnings. All 53 isolated checks passed using scripts/test.ps1. Covered provider size parsing, budget thresholds, competing reservations, cache footprint, stale cleanup previews, disabled history and local repacking. Updated an obsolete quota assertion after the first run and verified that unrelated errors retain their details. Inspected the synthetic Capacity screen.
- Remaining gaps include live provider usage and quota behavior, very large histories, sudden power or drive loss, clean Windows hosts and interactive PortableApps upgrades.
- Verified both the standalone ZIP and extracted PortableApps installer after relocation with restricted PATH, bundled tool versions, local Git synchronization, incomplete tool rejection and desktop smoke rendering.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.18.0-win-x64.zip | AF31152AFCF5D3D53A1CFB0AB9D649A4FC7F622E08F87E1F37C551D4C09DF519 |
| GitDrivePortable_1.18.0_English.paf.exe | 7F6850156E8451F3623C1B38A85CD476F117F0AA04890AB536E1E63D3DFC0BF8 |

## Version 1.17.0

Publication check using the packaged ZIP and a synthetic profile refreshed the dashboard and matched the other ten public renders byte for byte. All eleven gallery selections, zoom links and page-width checks passed in headless Edge at 320, 390, 768, 1024 and 1440 pixels.

- Release build passed with zero warnings. A first test run exhausted the build volume while package verification and large fixtures overlapped. Cleared disposable test binaries, kept release files and reran separately. All 51 isolated tests passed including concurrent browsing, incremental history refresh, offline snapshot export, author and path filtering, rename classification, multi-file restore with unrelated edits, backup protection, stale review and modified backup rejection.
- The standalone ZIP and extracted PortableApps installer both passed scripts/test-bundle.ps1 with a restricted PATH, relocated native tools, local synchronization, incomplete tool rejection and desktop smoke renders. Checked the synthetic Recovery, Backups and Diagnostics screens. Smoke assertions cover pagination and comparison selection.
- Still untested on physical USB removal, sudden power loss, fresh Windows installations and live providers. Real large-history performance, manual image and text comparisons, keyboard navigation and interactive installer upgrades need further testing. Local test disk exhaustion does not establish crash durability.
- Local SHA-256 digests for the four generated artifacts follow. These hashes were recorded before publication.

| Local package | SHA-256 |
| --- | --- |
| GitDrive-1.16.0-win-x64.zip | 891D6B2260FAD3990F5AD972F322130DFF6366D1F268C2309EF1A52A9C11B9A6 |
| GitDrivePortable_1.16.0_English.paf.exe | 29BE10ED36EAF0B2DA3779DB5106115E664BF4A63DAA89AC5E6494FB3F409D8F |
| GitDrive-1.17.0-win-x64.zip | E6A3080FD98040523061BC8EADD5D2E8F7C577816F813ADB2EA81BF07F8E609D |
| GitDrivePortable_1.17.0_English.paf.exe | 5E1AC5924B7E575D7202FF93D667F6C27FB80B6D11877473875FDA64EC799A37 |

## Version 1.16.0

The completed 1.16.0 PortableApps installer subsequently passed extraction, relocated launcher, native tool and both UI smoke checks under restricted PATH.

Windows build passed with no warnings. The isolated final suite passed 49/49 including a final pass in manual mode, pause gates, missing storage, sanitized diagnostic output, recovery of private moves and blocked restore/reset restart. The published ZIP passed relocated native tool checks and both WPF smoke modes including Diagnostics. The PortableApps build uses the same desktop and includes a separate relocation check. Physical device ejection, power cuts, live provider access and manual tray dialogs still need testing.

## Version 1.15.0

The full isolated suite passed 48/48 using a separate output directory after an earlier test process held a build file open. The Windows build, calendar UI persistence, isolated trigger tests, priority queue, timed pause, relay endpoint checks, pacing and nine-image gallery passed. Physical drive swaps, actual metered-network and battery transitions, hosted transfer speeds and multi-day runs remain unverified.

## Version 1.14.0

- Post-tag verification passed for the standalone ZIP and PortableApps installer after relocation with restricted PATH. The initial installer check used the newer 1.15 script and requested schedule.png. The version-matched 1.14 script passed.

Build and synthetic Portability tab smoke including manual backup passed. The isolated suite passed 45/45 and exercised imports, restore, invalid input, path variables and wrong volumes. Physical USB swaps and host sign-in remain untested.

## Version 1.13.1

- Windows build passed with zero warnings and errors. The isolated desktop and packaged smoke renders passed. Compared all seven public images against the packaged render. Only the versioned overview changed.
- Local README, guide, Pages and site link checks passed. Edge exercised each gallery view and checked horizontal overflow at 320, 390, 768, 1024 and 1440 pixels. Release downloads and public deployment require post-tag verification.
- No sync behavior changed. The previous application regression run passed 44/44.

## Version 1.13.0

- Built with zero warnings and errors. The isolated suite passed 44/44, including relocation of a PortableApps profile and its visible file, refusal of an incomplete marked layout and rejection of App as a sync root. The final offscreen Windows smoke render passed.
- Built a candidate with PortableApps.com Installer 3.9.26 and its supplied NSIS compiler. Extracted the .paf.exe via its 7-Zip utility into a fresh path with spaces and non-ASCII text. Verified the launcher, metadata and icons, offline files, Data/GitDriveData location, local Git sync, WPF screens and missing-tool rejection with a restricted PATH. Local documentation links passed.
- The package test checks extracted contents. Interactive installer screens, actual platform menu discovery, an in-place platform upgrade, sign-in on a second PC and physical removable-media behavior remain unverified. No hosted account was used.

## Version 1.12.0

- Release build passed with zero warnings and errors. Two intermediate test runs passed 40/42 and 41/42. Both exposed transient Windows access denial at the atomic private JSON replacement during different tests. Reused bounded sharing retries, added a brief lock regression and reran scripts/test.ps1 successfully with 43/43 checks passing.
- Tested the one-minute schedule, manual-only startup and explicit sync, portable root relocation, alias retirement, include and folder filters, stale preview rejection, backup updates, download retention, verified displaced content, mirror approval in both directions and unchanged Git HEAD during incoming operations. Real large-file boundary and standalone recovery checks passed.
- Offscreen WPF automation saved an interval and preview on a paused synthetic profile. Inspected the new backup page and dashboard renders. Local README, guide, Pages and packaged links passed. The seven-image gallery passed at 320, 390, 768, 1024 and 1440 pixels.
- Published a self-contained candidate and passed scripts/test-bundle.ps1 against a relocated copy without system Git or provider tools on PATH. It verified bundled tools, local sync and WPF smoke including the new tab.
- No live provider, clean-machine, removable-drive disconnect, multi-day scheduling, large backup set or power-loss test was performed. Schedules depend on the running app. External sources retain absolute paths.

## Version 1.11.0

- Release build passed with zero warnings and errors. The isolated suite initially passed 39/40. Re-initialization now archives a fifth item, the hash cache. Updated the assertion to verify five items, the archived cache and its absence from active state. A complete rerun passed 40/40.
- Persistent cache reload, invalidation, remote deletion with matching local metadata, full scan and a temporary Windows file lock passed. A synthetic interrupted Apply checkpoint followed by a local edit and reopened session published the edited bytes and cleared the journal. A simulated low-space budget was rejected. Marked capture debris was removed while unmarked and unexpected contents survived.
- Worker tests simulated suspend, network loss and reconnection using a local bare repository. Actual hardware sleep, session ending, VPN and provider availability, disk exhaustion during Git operations, physical power loss and large-library performance remain unverified.
- Offscreen UI smoke checked a synthetic pending plan, activity search and conflict selection without authorizing edits on a disconnected profile. Inspected both renders. Local documentation links and the gallery at five widths passed.
- The previous 1.10.0 ZIP also passed the relocated bundle, UI and packaged link checks with the tagged executable version.

## Version 1.10.0

- Release build passed with no warnings or errors. All 37 local regression checks passed. Added checks for each conflict choice, stale-copy rejection, backup contents, both plan directions and searchable typed diagnostic records. Existing two-device sync and safety tests passed with Git progress enabled.
- Offscreen desktop smoke passed with new Activity and Conflicts renders. Inspected the Activity screenshot and checked guide, site and README links.
- No live provider transfer rate, notification delivery, hardware disconnect or interactive file picker was tested. Estimates depend on available Git progress samples.

## Version 1.9.1

- All 36 isolated regression checks passed, including concurrent profile workers, account isolation and portable import.

- Release build passed with zero warnings and errors. The isolated Windows UI run verified the same Options window hosts two profiles, the active connection changes with the picker, an unsaved account field remains isolated and tray navigation restores the draft without opening a dashboard.
- The smoke run used the inline buttons to create, rename and duplicate disposable profiles. It checked the duplicate kept the saved remote with a separate folder and no active connection. The paused import, Storage tab exit and window shutdown checks passed.
- Inspected the synthetic combined profile and connection screenshot. README, Guide, Pages instructions and site links passed locally. The six-image gallery passed at 1440, 1024, 768, 390 and 320 pixels.
- Manual coverage remains for screen readers, real account sign-in, interactive removal and import confirmations and Windows sign-in. No live sync repository was used.

## Version 1.9.0

- Release build passed with zero warnings and errors. The isolated test suite passed 36/36 checks, including active-pass draining, storage integrity, recovery, branch-only history removal and profile independence.
- The offscreen Windows smoke run rendered the compact dashboard and all eight Options tabs with synthetic data. Checked browser link conversion for GitHub HTTPS, GitLab scp syntax, Codeberg SSH and rejection of file URLs. Inspected dashboard, connection, storage, safety, history and removal renders. The first run exposed hidden windows surviving profile shutdown. Added explicit window release and verified clean exit.
- A paused disposable profile opened Storage, switched to Sync safety, released its session, stayed paused and reopened Options on Connection. Existing exact-branch confirmation and import checks passed.
- Relative links passed for README, Guide, Pages instructions and the local site. All six gallery choices passed at widths of 1440, 1024, 768, 390 and 320 pixels.
- No live accounts or user data used. Browser and Explorer launches, high-DPI interaction, active transfers during rapid tab switches and real Windows sign-in remain manual checks.

## Version 1.8.2

- Reproduced a Windows directory-sharing conflict in a disposable profile. A watcher held the cache directory without delete sharing for 220 ms after entry.json appeared. Installation waited and then completed after release. Restoring the 32,000,000-byte file matched its original hash and no cache-* directory remained.
- The worker handoff test requested History during a real incoming sync, queued another pass, observed one completed pass and its baseline, reopened the same profile in recovery and verified that leaving a safety review pending did not publish a deletion. Tested temporary and persistent sharing errors, cancellation and integrity errors.
- An initial profile relocation fixture hit transient Windows access denial. Added bounded retries around that test directory move. Stopped the superseded run after it locked build outputs. The subsequent Windows x64 build passed with zero warnings and errors, and the published UI smoke render and documentation link checks passed.
- One run passed 35/36 with a failure during guarded replacement in the two-device test. The complete unchanged behavioral suite then passed 36/36. The separate replacement failure was not reproduced or attributed to a specific cause. Local mutation safeguards remain unchanged.
- After the guide edit, rebuilt with no warnings or errors. Synced a disposable bare repository twice and verified the committed .gitdrive/RECOVERY.md matched the embedded source with project link and introduction. The second pass added no commit.
- The affected 1.8.0 profile's baseline timestamp advanced after the reported error. The original process holding the folder was not identified. No integrity scan, Git command or repair was performed on the user's repository.

## Version 1.8.1

- Windows x64 Release build passed without warnings or errors. All 34 regression checks passed, including subject matching for sync and restore commits, an empty message and a Unicode subject with a separate body in a disposable repository.
- Published UI smoke checks exercised the time lookup, file-version layout and snapshot list. Inspected the rendered Git log column. Source links and six-image gallery checks passed at five widths from 320 to 1440 pixels. Native tooltip interaction and unusually long subjects remain manual checks.

## Version 1.8.0

- Built the Windows x64 Release solution without warnings or errors. Two simultaneous workers wrote different contents to the same relative filename in separate disposable Git repositories. The profile test moved an entire package, reopened its relative binding, checked draft duplication and startup flags, rejected overlapping folders and a busy legacy source, imported a baseline and integrity preferences and confirmed that removing a profile retained state.
- An intermediate run passed 33 of 34 checks when a rapid catalog update hit Windows access denial. Added bounded atomic rename retries and a held-file regression that verifies the in-memory name stays unchanged after a blocked save. The corrected scripts/test.ps1 rerun passed all 34 checks.
- Published UI smoke checks loaded two hidden profiles, exercised combined and separate notification icons and menus without exposing them, rendered Profiles, renamed and removed a profile and imported a synthetic legacy profile paused with its connection visible. Both shortcut formats round-tripped in a temporary directory. The publisher rejected an existing profiles.json fixture.
- Local source and package links passed. The six-image gallery passed Edge checks at 320, 390, 768, 1024 and 1440 pixels. Overview and Profiles images match the final sample renders.
- No live profile was imported or connected during these checks. Real Windows sign-in, tray interaction, removable-media changes and reauthorization on another computer still require manual validation.

## Version 1.7.2

- Observed a zero-byte private index.lock predating the running profile process. Verified ownership, checked for links and held handles and archived that one lock. The already-running app subsequently updated its index and saved successive baselines. No diagnostic Git command targeted the user's remote.
- The initial lock test exposed interference from unrelated newer Git processes. The full corrected scripts/test.ps1 rerun passed 32/32 checks. The lock test passed with fresh and held locks, mismatched ownership, a repository without a session lease and recovery of both nonempty and empty orphan locks. Archived bytes, working files and branch head were checked.
- In an extra isolated Windows checkout, a watcher cancelled sync on creation of index.lock while downloading a 32,000,000-byte file. Git released the lock and a retry restored identical bytes. Windows Release build and published UI smoke render passed. Local documentation links passed.
- A hard power loss, antivirus interference and a Git process that outlives the five-second grace interval remain untested. A long-running Git process predating the lock can defer automatic recovery.

## Version 1.7.1

- scripts/build.ps1 passed with zero warnings and errors. The isolated scripts/test.ps1 run passed 31/31 checks against the unchanged sync layers.
- The published Windows x64 smoke probe mapped six structured states to distinct tray images, updated the window and sidebar icons, hid and reopened the connection fields and checked that controls and the compact summary stayed visible. Inspected sample renders and the small badges. Live Windows shell grouping, tray hover and display scaling still need manual verification.
- Source and packaged documentation links passed. The local Edge gallery tests passed at five widths from 320 to 1440 pixels. No hosted account was used.

## Version 1.7.0

- Windows x64 Release build passed with zero warnings and errors. The first UI probe caught a read-only WPF percentage binding. The corrected build passed the relocated package probe with stripped PATH, bundled Git/GCM/gh/glab, two local clients, scheduled verification, normal and portable UI smoke renders and incomplete-package rejection. Inspected Usage, Duplicates, Integrity and Overview. Rebuilt and rendered again after correcting the singular duplicate caption.
- Storage fixtures checked filters, equal sizes with different content, shared archive accounting, cancellation, ordinary branch edits and local edits. Changing a remote archive part with healthy staging failed verification, preserved local edits and left the prior successful report intact. A separate disposable bare-repository run enabled monthly checks before first sync, observed deferral, then verified the one-file branch on the next pass.
- The initial suite passed 30 of 31 checks. Windows denied a private directory rename during re-initialization. After adding bounded directory retries the re-initialization test passed, including rollback on a locked baseline. The full scripts/test.ps1 rerun passed all 31 checks with BaseOutputPath set to bin/storage-final/ for isolation.
- Local source and packaged documentation link checks passed. Headless Edge exercised five screenshot choices at widths 320, 390, 768, 1024 and 1440, including image decoding, selected links, internal anchors and horizontal overflow.
- Remaining manual checks include Explorer selection, a real month of background operation, large repositories, provider authentication and clean-machine behavior. No hosted repository was used.

## Version 1.6.2

- Release build passed with zero warnings and errors. The packaged offline UI and relocated tool tests passed. Inspected overview, repository setup, safety and file-version renders using synthetic data. Only the smoke fixtures and documentation packaging changed in the app. No sync logic changed.
- Tested the static site in headless Edge under /GitDrive/ at 320, 390, 768, 1024 and 1440 pixels. Checked the gallery, decoded images, enlargement links, internal navigation, an FAQ toggle and document width. Parsed the manual workflow YAML and checked its upload directory. Checked local links in the README, user guide, publishing notes and site. Added the missing changelog to the portable output and rechecked packaged README and guide links.
- No remote publication, release upload or GitHub Actions run. Hosted Pages permissions and external repository links require verification after publication.

## Version 1.6.1

- Verified the annotated 1.6.0 source tag resolves to release commit 4971371. Tested the post-commit hook in an isolated Git repository with an initial version, an unchanged version, a patch increment and a collision. Exactly two tags remained at their original release commits. The Release build passed with zero warnings and errors.
- The hook is local to the checkout. Other clones require installation or manual invocation. No remote tag publication was requested.

## Version 1.6.0

- Release build passed without warnings or errors. All 29 tests passed using scripts/test.ps1 with a separate build output path. Recovery tests used disposable local bare repositories. Checked file version enumeration, recently deleted lookup and disappearance after restoration, export of an 80,000,001-byte archived file, refusal to replace an export, preservation of an unrelated unsynced edit, stale local review rejection, verified backup contents, one-shot consent, forward commit ancestry and idle sync after restore.
- Published a self-contained win-x64 directory and relocated it with Windows-only PATH. Bundled Git rejected a stale restoration after a second device pushed a new file. A fresh preview restored the deleted file and retained the other device’s changes. Both normal and portable UI runs passed, including date lookup with a synthetic snapshot. Inspected safety and recovery renders and corrected the outer margins for the smoke captures.
- No live hosted repositories or personal data used. Remaining checks include large and non-linear histories, external history rewrites during restore, low disk space, crash recovery during publication/materialization, unusual time zones and user-driven accessibility checks. Enumeration follows first parents, loads each relevant tree and manifest, and may be slow. Private backups have no automatic expiration.

## Version 1.5.0

- Release build passed without warnings or errors. All 28 tests passed. Isolated checks covered high-entropy overwrites, invalidation of approval after local changes, bidirectional deletion holds, managed empty snapshots, exclusion of a directory and preserving divergent excluded files.
- Published the Windows ZIP and passed relocated bundle tests including full deletion review on both devices, smoke renders, portable selection and missing-tools rejection. No live accounts used. Safety detection is heuristic. Adversarial behavior, very large workloads and interrupted reviews need broader validation.

## Version 1.4.0

- All 27 checks in scripts/test.ps1 passed, including three-provider account and visibility guards, scoped native helpers and a simulated Codeberg HTTP transport covering expired credentials, redirects, failures and single-attempt creation.
- The publish script rejected an isolated output directory containing GitDriveData before packaging any files.
- Release build passed with zero warnings and errors after waiting for the earlier suite to release its test DLL.
- Relocated the Windows package into a path containing a space and an accented character. The restricted-PATH bundle test passed with isolated two-client synchronization, both profile modes, three provider dialogs, simulated private creation, missing-tool rejection and Windows shortcut creation, inspection, retargeting and removal in disposable directories. Inspected the main and Codeberg setup renders.
- Launched the published application with --background and a quoted disposable profile. A saved fixture reached binding and correctly stopped at a missing established folder before running Git. A duplicate instance exited successfully while the first stayed running. Closed the isolated test instance.
- Bundled GCM recognized the configured Forgejo authorization, access and loopback endpoints in a disposable namespace with interaction disabled. The expected no-prompt failure was observed.
- No changes to the real Startup folder or saved profiles. Actual Windows sign-out/reboot, Codeberg browser consent, credential renewal, repository creation and hosted sync remain unverified. Provider tests use simulated responses.

## Version 1.3.0

| Check | Outcome |
| --- | --- |
| Release build of complete solution | Passed with zero warnings and errors |
| Storage/domain/integration suite | Passed: 26/26 checks on SDK 10.0.405 / .NET 10.0.16 with bundled Git selected, including new resolver/partial-bundle guards and all provider/storage/sync/maintenance regressions |
| Complete Windows x64 publish | Passed: v1.3.0 app/tree and `artifacts/v1.3.0/GitDrive-1.3.0-win-x64.zip`, including .NET/Desktop 10.0.16, Git/GCM/SSH and both provider CLIs |
| Native package and desktop smoke | Passed in a relocated space/non-ASCII path with child PATH restricted to Windows directories: native versions, GCM, CLI helper/shell resolution, isolated two-client synchronization, UI/private/review controls and missing-tools failure. No live authentication/creation or user profile was used |

The first test run exposed read-only Git object attributes during disposable test-directory cleanup. Cleanup now clears file attributes only inside verified test roots before removing them. Subsequent integration checks exposed Windows `File.Move(..., overwrite: true)` failing while the destination was held against writes. A native probe and full regression suite verified `File.Replace` for existing destinations; new destinations still use non-overwriting moves.

The final passing regression run includes refusal to recreate an established missing sync folder, canonical ordering of deserialized manifests, reuse of matching remote object representations, recovery for empty object directories left after pruning and storage-layer placement of filesystem/watcher concerns. A final desktop-only pass corrected button contrast and wrapped long activity/error messages; the portable publish and UI smoke render were repeated for those UI changes.

## Automated coverage

The executable suite tests three-way merges and deterministic conflict copies; unsafe paths and manifests; actual raw 80,000,000-byte and compressed 80,000,001-byte files; gzip before split with highly compressible data; actual 50,000,000-byte compressed parts; empty files; round-trip hashes; corrupted stored bytes; declared decompression limits; preservation of an edit made during staging; and staging failure before local deletions.

Git integration checks cover empty branch initialization, two-client add/update/rename/delete, Unicode filenames, restoration of old content after pruning, an actual 80,000,001-byte file downloaded as an ordinary original file, simultaneous edit conflict copies, unavailable remotes and retry, no-op commit suppression, a real rejected concurrent push, baseline-save interruption recovery, refusal of unrelated source trees, profile identity rebinding and missing-root protection. A real filesystem watcher test verifies that creating a file causes an automatic background commit/push and can then be downloaded by another device.

Account regressions use real local repositories to verify separate private-cache `credential.username` values, changing the selected account without rebinding/resetting the baseline, clearing the selection, and reading settings saved before the username field existed. Error tests verify that GitHub repository-not-found and authentication failures explain account access, while unrelated failures retain their details and other hosts do not receive GitHub-only instructions.

The UI smoke run uses a separate test profile, suppresses the tray and places the window off screen. The captured setup window, including the account field and sign-in button, was visually inspected. This checks XAML/resource loading and packaged launch; it does not exercise clicking sign-in or tray controls.

## User-reported GitHub access repair

A user-authorized read-only `git ls-remote` reproduced “Repository not found” outside GitDrive. The user confirmed that the account with repository access differed from GCM's saved account. The selected username was applied only to the verified private cache and existing profile settings, preserving the folder/branch binding and baseline; global Git settings and unrelated accounts were left intact.

An interactive GCM browser login launched from the tool environment did not present a visible browser window. That attempt was cancelled and replaced with GCM's console device login. The device flow displayed an authorization URL and one-time code, then exited with `expired_token` before authorization completed. That diagnosis did not verify hosted access; a later successful read-only check is recorded in the v1.1.0 section below. No authorization codes or tokens are recorded in this file. No direct push was issued during diagnosis.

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

## Readable repository layout (v1.0.0 / protocol v2)

- Implemented original-path ordinary files and archive-only large-file fragments under `.gitdrive`, with the manifest and standalone recovery resources in that reserved namespace. Raw content cache entries remain private outside the Git checkout.
- Followed the user's follow-up that backwards compatibility is unnecessary: no old-format reader/writer or migration command remains. Unsupported protocol versions/baselines are rejected.
- Full behavioral regression suite passed 15/15. Ordinary clone checks confirmed original-path documents, user root `manifest.json` and `objects/` data, ignored files still being stored, and private Git filters being disabled. Normal Git add/edit/delete changes were reflected back into the synced folder.
- Invoked the repository's exported recovery script with Windows PowerShell, without GitDrive assemblies/.NET 10. It recovered a file over 80 MB from two gzip fragments and verified the original SHA-256. Corrupt parts, overlapping/nonempty destinations and traversal metadata failed without producing the affected large file or escaping the output root.
- Existing real 80,000,000-byte / 80,000,001-byte and 50,000,000-byte part checks passed alongside two-device sync, conflicts, rejected pushes, offline recovery, interrupted-baseline recovery and account isolation.
- An initial clone-byte assertion encountered Git's configured Windows newline conversion. The byte-preservation check now explicitly disables clone-time autocrlf; ordinary external Git clients retain their normal newline/attribute semantics. A changed-original-size test also confirmed that matching cached compressed bytes are reused while decompression still enforces the claimed size and original checksum.
- All tests used disposable local bare repositories. The user's live repository, profile and original files were not migrated or rewritten.
- Final full Release build passed with zero warnings/errors; self-contained v1.0.0 publish and packaged UI/tray-resource smoke passed. The version label and readable-layout hint were visually inspected.

## Empty repository recovery and maintenance (v1.1.0 / protocol v2)

- User-authorized read-only diagnostics found a configured remote storage branch whose fetched commit tree contained zero files, while the private baseline/cache still described six protocol-v1 files. Native Git account access succeeded for branch listing and an isolated fetch. No live sync, profile reset, data push or history rewrite was executed; the running older application and originals were left untouched.
- Fixed absent-branch/empty-tree bootstrap before obsolete baseline parsing. Local files survived and were uploaded in both cases; an existing empty commit remained an ancestor. A separate valid zero-file-manifest test confirmed intentional deletions still propagate.
- Re-initialization tests verified an active lease rejects maintenance, a locked baseline causes completed cache moves to roll back, four private state items are archived successfully, original hashes/settings/binding are preserved, the remote head is unchanged by reset itself and subsequent normal sync recreates a v2 baseline.
- History-reset tests prepared a snapshot without pushing, retained unsynced additions and simultaneous-edit conflict copies, required exact branch confirmation and produced exactly one parentless reachable commit. An unrelated branch and tag kept their prior heads. Two clients reconnected without reintroducing old history.
- Guard tests rejected a newer remote head through the explicit lease, refused a consumed preview, rejected a local edit after review and preserved a server's head when non-fast-forward updates were disabled. Protected-branch behavior is simulated with a disposable bare remote's receive policy; hosted protection rules remain untested.
- `scripts/test.ps1` passed 20/20 checks. Existing 80 MB boundaries, actual 50 MB parts, standalone PowerShell recovery, corruption/path guards, watcher, offline/conflict/race/restart and account regressions all passed. Every integration remote was local and disposable.
- `scripts/build.ps1` passed with zero warnings/errors. Published the self-contained Windows x64 bundle with `scripts/publish.ps1 -OutputDirectory artifacts/v1.1.0/win-x64`. The application feature version is 1.1.0; the persistent storage protocol remains v2.
- The packaged smoke command used an isolated data directory, no saved connection and a synthetic history preview. It exported `artifacts/v1.1.0/ui-smoke.png`, `repository-tools.png`, `history-reset-preview.png` and `tray-icon.png`, and exited with code 0. Confirmation was disabled for empty, incorrect and differently cased text, and enabled for the exact branch name. The dialog keeps confirmation controls outside the scrolling review area. Rendering was visually inspected; no maintenance or network operation was invoked by the smoke check.
- Recorded the user's branch-only scope, bootstrap/re-initialization semantics, preview/lease protocol and retained-copy limitations in the regeneration/architecture/storage/decision documents. These controls do not implement a legacy reader or migrator and do not promise permanent deletion or host quota reclamation.

Remaining gaps for this change: manual maintenance clicks against an explicitly chosen hosted test repository; hosting-provider retention/branch rules and quota effects; busy multi-device history-reset coordination; faults between accepted remote rewrite and local cache/baseline completion; full high-DPI/accessibility/long-target-name interaction. Existing general release-readiness gaps above still apply.

## Browser sign-in and repository creation (v1.2.0 / protocol v2)

- Added GitHub.com/GitLab.com personal-account browser onboarding, private-by-default creation and automatic settings/connection setup. Existing bound profiles use a separate state directory/window and nonoverlapping folder; the existing profile is not rebound. Provider adapters and native subprocess details remain outside Core/Application.
- The complete `scripts/test.ps1` run passed 25/25 checks. New deterministic provider-response simulations exercised helper preflight, browser flags, one-time-code extraction, account identity, private/empty create payloads, response owner/URL/visibility verification, explicit public opt-in, invalid names, changed accounts, malformed/foreign/public-on-private results and failed creation with no command retry/adoption. These simulations did not contact either provider.
- Environment/credential checks verified inherited token/debug/config-count overrides are removed, private metadata/Git config paths are scoped under the profile, empty keyring metadata is accepted and known nonempty plaintext-token fallback is removed with a redacted error. Settings round-trip the optional credentialProvider; old settings without it remain on their established credential path, and foreign-host/provider pairings are rejected.
- A real local `git config --get-all` process for each provider verified the command's host-specific empty helper reset followed by the selected official CLI helper, with no global config write. No token was retrieved and no remote was contacted.
- Downloaded official gh 2.108.0 and glab 1.140.0 portable Windows x64 releases into ignored `.tools/provider-cli-check` solely for `--version`/`--help` validation. Verified auth git-credential capability and browser-login/API flags. The tools were not installed globally, no sign-in was executed and no credentials were read. They are not bundled in the portable GitDrive package; users need the appropriate official CLI on PATH.
- Final full Release build passed with zero warnings/errors. Published the self-contained Windows x64 package through `scripts/publish.ps1 -OutputDirectory artifacts/v1.2.0/win-x64`. The storage protocol remains v2; application 1.2.0 is a compatible feature release.
- Packaged UI smoke passed with exit code 0 using a separate profile. Rendered overview, repository tools, history preview and `create-repository-github.png` / `create-repository-gitlab.png`. Both creation dialogs had Private checked and creation disabled before sign-in. A synthetic in-process provisioner then exercised the actual sign-in/create button handlers and modal result for each provider, verified the displayed account/default-private request and produced `create-repository-<provider>-review.png`. Reviewed renders were visually inspected. This synthetic flow never starts automatic synchronization against the sample URL.
- No live user profile, remote, history or account authorization was changed during this task. All prior isolated Git data-loss/integrity/conflict/watch/maintenance regressions passed in the full 25-check run. Regeneration, architecture, decisions, README and working instructions record the new request, dependencies, scope and recovery semantics.

Remaining gaps: actual interactive authorization/OS-keyring refresh with both providers, hosted repository creation/privacy/push acceptance under dedicated test accounts, duplicate/quota/organization policy responses, manual second-profile launch/reconnect, cancellation/power loss around accepted creation, high-DPI/accessibility and clean-machine dependency installation. Browser/host success is implemented but has not been validated against live accounts; the local simulations and CLI help checks must not be presented as live end-to-end testing.

## Bundled native tools and complete ZIP (v1.3.0 / protocol v2)

- The user requested bundled Git/GitHub/GitLab tools with no separate end-user installs. Added pinned official MinGit 2.56.1.windows.2, including GCM 3.1.0/OpenSSH/shell/supporting files, gh 2.108.0 and glab 1.140.0. All original archive contents and licenses/notices are retained under tools/. The source repository contains the manifest/scripts only, not downloaded binaries.
- Verified Git/GitHub archive SHA-256 values against official release asset digests and GitLab against its official checksums.txt. The packaging script checks both new downloads and cached archives before extraction. A deliberately modified cached Git ZIP was rejected before extraction/execution, without publishing an executable from it. Staging/output containment, archive-path/link checks and owned-output replacement are implemented; exhaustive hostile-archive/race fuzzing remains out of scope.
- Full `scripts/test.ps1` passed 26/26 with bundled Git prepended to child PATH and the package's Git system config selected. Actual `git --version` for the run reported 2.56.1.windows.2. New coverage checks app-relative priority, spaces/non-ASCII paths, malformed/partial bundle rejection, child PATH/config isolation and unchanged parent PATH. All prior provider/account/storage/boundary/conflict/offline/watch/history/re-initialization checks passed.
- `scripts/build.ps1` passed with zero warnings/errors. Published the self-contained Windows x64 tree through scripts/publish.ps1, with RequireBundledTools assembly metadata, the tools manifest/config/notices, and the complete portable ZIP. The storage schema remains protocol v2, with unchanged 80,000,000-byte / 50,000,000-byte limits.
- `scripts/test-bundle.ps1` relocated the package into `.tools/bundle-probes/GitDrive space-é-<id>`, used only Windows directories on PATH, and injected an invalid inherited GIT_EXEC_PATH. All three native executable paths resolved inside the relocated copy. Version output matched the pins; GCM --version, both CLI Git-helper help commands and Git shell aliases invoking the bundled CLIs succeeded.
- The packaged headless diagnostic created an isolated local bare repository and two sessions. Add/download, peer edit/download and deletion propagation passed with the bundled Git. It never loaded a saved profile or contacted a hosted remote. Reports and generated local state remain under the probe directory for inspection.
- Packaged UI smoke passed with included-tool text and hidden installation links, the existing icon/version/resource/history checks, private defaults and simulated reviewed creation for both providers. The bundled GitHub creation render was visually inspected. A separate published executable copied without tools failed with exit code 1 and a repair report even with the bundle-required compilation mode. That negative check first exposed a UI-context deadlock while writing the diagnostic error JSON; running both success/failure writers on the worker pool fixed it, and the package check was repeated successfully.
- Anonymous HTTPS ls-remote checks against the public Git for Windows GitHub repository and public GitLab CLI repository both succeeded with bundled Git and Windows-only PATH. Credential helpers were explicitly disabled and an empty Git global-config path selected for those two probes; no account authorization, credentials or user remote was involved.
- The complete ZIP is the distribution artifact. scripts/test-bundle.ps1 supports extracting that ZIP directly as well as checking a directory. Publishing after the final source commit refreshes executable commit metadata and the ZIP. Existing user applications/profiles/remotes/history and machine PATH/tool installations were not changed.

Remaining gaps: fresh Windows VM/clean-OS testing rather than PATH isolation; real hosted browser/credential refresh and repository creation with the bundled executables; broader SSH-agent/proxy/corporate CA scenarios; signed installation/update flow; independent public-release license/source-delivery review (upstream notices, package versions and source/build references are supplied in THIRD_PARTY.md). These are not claims of a production release or legal certification.

## 2.1.0

Release build passed without warnings. The suite passed 60/61 on the initial run. Historical versions ran out of disk while extracting a package, then passed separately after freeing disk. Encrypted sync passed again after disposable staging was added. Go recovery tests passed for selective restore, wrong identity, damaged data and existing output. WPF rendered 44 images. The relocated ZIP passed bundled tools and smoke checks, including protected key generation. PortableApps verification was still running at commit time. No live provider, interactive Windows lock or independent security audit was performed.

The 2.1 PortableApps installer subsequently passed extraction and relocated checks with the tagged 2.1 script. An initial run used the 2.2 checklist, which expected a key-management screenshot introduced in 2.2.

## 2.2.0

Release build succeeded without warnings. The full suite passed 62/62. After finalizing device settings and the recovery fixture, scripts/test.ps1 -Filter Encrypted passed 2/2 and the portable filter passed 5/5. A standalone Go test decrypted the protected backup and restored both raw data and an 80,000,001-byte archive from a .NET-created clone. Checked passphrase replacement, rejection of a different backup, two recipient keys, device list mismatch, changed source, nonempty destination, readable conversion and staging cleanup. WPF smoke produced 45 images. Both Windows x64 packages passed extraction and relocated tool and UI tests with system tools excluded from PATH. Generated SHA256SUMS.txt beside each version's archives.

Tests used local repositories. Interactive installer upgrades, live hosted sync, Windows lock and idle transitions, physical USB removal, human console passphrase entry and an independent security audit remain unverified. Local metadata, backups and visible files remain readable. Large vaults incur full payload verification and helper process overhead.

## GitHub publication for 2.2.0

Confirmed the remote annotated 2.1.0 and 2.2.0 tags and their target commits. Verified both public 2.2.0 download URLs returned HTTP 200 and GitHub asset digests matched local SHA-256 checksums. Reviewed the sample screenshots. Local Edge tests opened all 21 gallery images and checked zoom targets and horizontal fit at widths of 320, 390, 768, 1024 and 1440 pixels.

### README review for 2.2.0

Checked the setup order, key controls and recovery instructions against the desktop implementation, guide and release notes. Verified local README targets and Markdown heading anchors. Both 2.2.0 package URLs and the public key-management screenshot returned HTTP 200. Documentation only. No application rebuild.

## 2.2.1

The Windows x64 release build passed without warnings. Both publish scripts produced the same 75,919,977-byte desktop executable, down from 174,188,642 bytes in 2.2.0. All 369 staged ZIP entries and all 381 staged PortableApps entries matched their size reports after extraction. The PortableApps extractor also emitted installer support files, so the second size check covered 389 files. No installed file reached the warning threshold. The complete ZIP is 169,443,514 bytes. The PortableApps installer grew from 111,136,548 to 131,117,021 bytes. Both are distribution containers.

The boundary test used an extensionless nested file at 90,000,000, 90,000,001, 99,999,999, 100,000,000 and 100,000,001 bytes. It verified warning and rejection behavior and CSV paths and sizes. Both relocated packages passed the no-system-tools checks for startup, bundled Git synchronization, WPF screens and protected key creation. The packaged age helpers matched the helper used for encrypted sync and recovery tests. No cold-start benchmark, interactive installer upgrade or live provider test was performed.

The full suite passed 62/62 including two-device sync, large-file boundaries, history, encryption, key recovery and standalone restoration. The five package size cases were run separately and are now included in scripts/test.ps1.

## 2.2.2

Release build passed without warnings. The desktop smoke test generated 43 images and checked the two section headings, all 17 remaining pages and the absence of both retired pages. Visually checked the sidebar at its default size. All 19 gallery images passed Edge navigation tests at five widths. Checked 44 local README references. Both the ZIP and PortableApps installer passed relocated startup, UI and local Git checks with system tools excluded. Largest installed file was 75,898,488 bytes.

The full run passed 61/62 including the direct connection probe and verified pre-restore copy checks. The abandoned index lock fixture was newer than unrelated active Git processes. Changed only the test timestamp to predate system boot and reran the private index locks test successfully. All five size boundary cases passed. No live repository or user data was used for tests.

### GitHub publication for 2.2.2

Confirmed the annotated remote tag targets 39aea69. Published the pending 2.2.1 release, then 2.2.2 as latest. Both 2.2.2 assets matched local SHA-256 digests and both public download links returned HTTP 200. Tested 19 gallery images, zoom targets and horizontal fit in Edge at widths of 320, 390, 768, 1024 and 1440 pixels.

## 2.3.0

Release build completed with zero warnings and errors. All 62 regression checks, the recovery helper tests and five size boundary cases passed. The Windows UI smoke run produced 43 images. Checked the page order, profile switching, Add and Duplicate routing, hidden connection controls and rejected recipient selection before a choice, explicit readable setup, encrypted template protection and a real backup verification challenge. Reviewed Profiles, Encryption and Connection screenshots. Local links in README, guide and site resolved.

Built both Windows x64 packages and generated SHA256SUMS.txt. Both passed relocated startup, bundled tools, local sync and WPF checks with system tools excluded. Largest installed file was 75,901,051 bytes. No live provider sign-in, remote repository creation or manual file picker interaction was tested. No external publication in this step.

### GitHub publication for 2.3.0

Confirmed the annotated tag points to 4187c1f. Direct uploads were interrupted. Reassembled both packages in a GitHub Actions job using temporary draft assets, verified the original SHA-256 digests and removed all temporary assets before publication. Confirmed GitHub lists 2.3.0 as latest with only the ZIP and PortableApps installer. Both public download links returned HTTP 200.

Checked local README, guide and site links. Tested all 20 gallery images and zoom links in Edge at widths of 320, 390, 768, 1024 and 1440 pixels. Added the Connection screenshot to the offline documentation asset list for subsequent builds. The published packages retain the documentation bundled at the tagged commit.
