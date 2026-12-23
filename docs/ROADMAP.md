# Roadmap and remaining scope

The v2.2.0 implementation is an evaluable Windows preview. Priorities below preserve the original Windows-first goal and portable architecture. A checked build is not equivalent to a production sync product.

## 1.16.0 · Safe removal and diagnostics

Drain or cancel workers before exit. Offer a guarded final pass for active profiles. Journal restores and history removal separately, require review after interruption and roll back interrupted private re-initialization moves. Keep diagnostic exports free of identifiers and preserve both portable layouts and protocol v2.

## 1.17.0 · History search, comparison and recovery backups

Browse through an independently leased private Git cache, index first-parent logs incrementally and warm per-commit file indexes in the background. Support offline reading, search, comparisons, snapshot export and guarded multi-file or folder recovery. Keep backup retention local, protected and explicitly reviewed. Preserve protocol v2 and both portable layouts.

## 1.18.0 · Storage capacity and repository health

Account for the history cache and profile footprint, sample growth, estimate outbound changes and compare hosted usage. Reserve volume space across active sync plans. Support optional history caching, reviewed cleanup, Git verification, local repacking and analysis of file versions. Preserve portable layouts and protocol v2.

## 1.19.0 · All profiles, activity and appearance

Add a shared dashboard with per-profile controls, transfer totals, global and timed pauses, searchable activity, filtered exports, quiet hours, appearance preferences and manual release checks. Keep individual sync policies intact and store settings under the portable data root.

## 1.20.0 · Sync issues and restart checks

Verify compressed archives on interrupted sync, validate exact private Git tree spelling and reject ambiguous Unicode names. Guard hard links on Windows, defer eligible busy files and surface actionable issues in Options. Keep storage protocol v2 and both portable layouts.

## 1.21.0 · Portable updates and maintenance

Add opt-in release checks, a stable or preview feed, package selection by portable layout, verified downloads and explicit installation review. Back up ZIP application files for rollback, hand off PortableApps installation to the user and verify tool inventories. Include appearance and alert preferences in full catalog backups.

## 1.22.0 · Repository browser

Add a profile-local repository browser with verified accounts, filtered repositories, private-by-default namespace creation, and an isolated branch check. Support GitHub, GitLab, Codeberg, self-hosted GitLab, Gitea and Forgejo, plus explicitly trusted bare Git folders. Keep protocol v2 and both portable layouts.

## 1.23.0 · Performance

Add profile-specific bounded parallel file hashing, incremental file rename invalidation, verified checkout reuse, configurable full verification and gzip effort, and scan statistics. Keep protocol v2, the strict 80 MB threshold, the 50 MB part cap and both portable layouts.

## Before using important data

- Manually validate GitHub, GitLab, Codeberg and self-hosted HTTPS/SSH authentication, including expired credentials, proxy/VPN behavior and protected branches.
- Test on a clean Windows x64 machine without an installed .NET runtime. Validate the portable bundle, tray behavior, sleep/wake, logout/shutdown, antivirus interactions and accessibility.
- Add crash/fault injection at every transaction boundary, disk-full handling, interrupted archive capture, cancelled Git processes and file/directory replacement races.
- Stress-test the normal sync journal with real power loss and concurrent edits. Exercise restore and maintenance journals under actual hardware interruptions.
- Define provider quota/retention budgets and measure provider-side usage. Explicit reviewed storage-branch history removal is implemented; hosted-provider/protection/retention behavior and multi-device coordination need further manual validation. Never schedule automatic pruning.
- Exercise large-deletion review, safety heuristics and the recovery UI on very large histories. Measure cold and warm history indexing and verify cleanup limits on removable volumes.
- Review namespace compatibility, Unicode equivalence and case-only rename handling on each target filesystem.
- Perform independent security and data-loss review. Add corruption/fuzz tests for remote manifests and compressed content.

## Windows product work

Windows 1.10 adds transfer visibility and conflict review. Windows 1.11 adds incremental hashing, interrupted-pass recovery, disk estimates, spool cleanup and Windows lifecycle handling. Windows 1.12 adds backup, download, reviewed mirrors, scheduling, preview and selective sync. Encryption and metadata changes require separate protocol review. Files on demand remain future work.

- Test the optional Startup shortcut across actual Windows sign-outs, removable drive changes and Windows startup policies. Keep any future signed updater compatible with the portable package.
- The portable ZIP now includes Git/GCM/SSH and both provider CLIs. Validate it on a fresh Windows machine, maintain deliberately pinned security/servicing updates, and complete matching source delivery/license review before a public binary release. No automatic native-tool updater is implemented.
- Manually validate the implemented gh/glab and Codeberg GCM browser sign-in, private personal-repository creation and automatic connection against dedicated hosted test accounts. Validate onboarding to organizations/groups and self-hosted instances, with explicit account/namespace/permission review. Keep credential storage with established OS/helper infrastructure. Existing GitHub URL connections retain GCM.
- Extend structured diagnostic events with more actionable remediation and validate notifications on clean Windows installations.
- Exercise the 1.14 profile transfer and volume checks on removable disks. Validate 1.15 cancellation, shared scheduling, time zones, Windows network cost and HTTPS pacing across providers.
- Measure hash-cache hit rates, private Git staging costs and memory use with large collections and frequent renames.
- Validate the free-space estimates on multiple volumes, quotas and removable media. Keep cleanup limited to recognized private spools.
- Extend tests for native locked-file conditions, long paths, ACLs, hard links and network transitions.
- Add empty-directory metadata and file timestamps only with a documented protocol change or compatible extension.

## Explorer and mount integration

Use the [Windows Cloud Files API](https://learn.microsoft.com/en-us/windows/desktop/cfapi/build-a-cloud-file-sync-engine) for registered sync roots, placeholder status and files on demand. This is a separate platform adapter and requires a durable hydration journal, cancellation, pinning/dehydration policy, compatibility testing and status reporting.

If a literal drive-letter virtual mount is required, evaluate the mount/provider architecture explicitly. The current folder implementation must remain described as a folder. A driver or virtual filesystem adds installation and compatibility responsibilities.

## Other platforms

| Target | Reusable pieces | New work |
| --- | --- | --- |
| Linux x64/ARM64 | Core, engine, storage format, most infrastructure | Desktop shell, credential integration, lifecycle, filesystem tests; optional FUSE mount |
| macOS | Core, engine, storage format | Native or cross-platform shell, keychain/Git integration, File Provider, signing/notarization, Unicode/case tests |
| Android | Core/protocol and reconciliation rules | Mobile UI, document provider, lifecycle-aware transfers, secure credentials, mobile-friendly Git transport |
| iPhone/iPad | Core/protocol and reconciliation rules | iOS UI, File Provider extension, background-task coordination, sandboxed storage and native Git transport |

Do not assume native Git executable availability or unrestricted continuous background execution on mobile. Transport and scheduling are ports specifically to permit alternative implementations. Every new client must pass shared storage-format and conflict tests against the Windows reference before claiming interoperability.

## Later storage evolution

- Measure large selective sync workloads and evaluate history indexing before redesigning the backend.
- Consider content-defined chunking or compression variants only with a versioned protocol and documented breaking changes; backwards compatibility/migration tooling is only added if requested.
- 2.1.0 implements opt-in client-side encryption. Keep readable v2 as the default. GitDrive uses [age](https://github.com/FiloSottile/age) for encrypted files and manifests with opaque paths. Require independent recovery, key backup and restore checks, safe locked startup and authenticated decryption before writing. Document visible sizes, commit times and local plaintext. Migrate by explicit copy to a fresh repository. [Existing Git history and clones](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository) may retain plaintext. Never rewrite shared history automatically.
- Large logical uploads may need a staging protocol across multiple commits to respect host push limits. Define reader visibility and cleanup before implementing it.

## 2.2.0 · Key management and recovery

Implemented separate device identities, verified recovery copies, local passphrase changes, optional idle locking and copy-based rotation. Future review should cover large vault performance, stronger local data protection and independent security assessment.
