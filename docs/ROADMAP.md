# Roadmap and remaining scope

The v1.7.0 implementation is an evaluable Windows preview. Priorities below preserve the original Windows-first goal and portable architecture. A checked build is not equivalent to a production sync product.

## Before using important data

- Manually validate GitHub, GitLab, Codeberg and self-hosted HTTPS/SSH authentication, including expired credentials, proxy/VPN behavior and protected branches.
- Test on a clean Windows x64 machine without an installed .NET runtime. Validate the portable bundle, tray behavior, sleep/wake, logout/shutdown, antivirus interactions and accessibility.
- Add crash/fault injection at every transaction boundary, disk-full handling, interrupted archive capture, cancelled Git processes and file/directory replacement races.
- Add a durable operation journal if stronger crash/rename guarantees are required. The baseline-last design is retryable, but multi-file application is not transactional.
- Define provider quota/retention budgets and measure provider-side usage. Explicit reviewed storage-branch history removal is implemented; hosted-provider/protection/retention behavior and multi-device coordination need further manual validation. Never schedule automatic pruning.
- Exercise large-deletion review, safety heuristics and the recovery UI on very large histories. Consider incremental history indexing and retention controls for verified local backups.
- Review namespace compatibility, Unicode equivalence and case-only rename handling on each target filesystem.
- Perform independent security and data-loss review. Add corruption/fuzz tests for remote manifests and compressed content.

## Windows product work

Version 1.7.0 adds local storage accounting, duplicate review and manual or monthly integrity checks. The proposed 1.8 milestone covers multiple profiles, conflict review, tray controls and transfer progress. Backup workflows follow in 1.9. Encryption and metadata changes require separate protocol review. Files on demand remain future work.

- Test the optional Startup shortcut across actual Windows sign-outs, removable drive changes and Windows startup policies. Keep any future signed updater compatible with the portable package.
- The portable ZIP now includes Git/GCM/SSH and both provider CLIs. Validate it on a fresh Windows machine, maintain deliberately pinned security/servicing updates, and complete matching source delivery/license review before a public binary release. No automatic native-tool updater is implemented.
- Manually validate the implemented gh/glab and Codeberg GCM browser sign-in, private personal-repository creation and automatic connection against dedicated hosted test accounts. Extend onboarding to organizations/groups and self-hosted instances, with explicit account/namespace/permission review. Keep credential storage with established OS/helper infrastructure. Existing GitHub URL connections retain GCM.
- Persist bounded diagnostic logs with redaction, actionable remediation and export controls. Current activity is an in-memory list.
- Improve file progress/cancellation, conflict review, multiple profiles in one window and profile migration/export.
- Add a file journal/hash cache to avoid hashing the complete collection on each event while retaining periodic integrity scans.
- Implement staged storage/disk budgets and safe cleanup of abandoned app-owned spools. Avoid deleting reserved temporary files that may contain recoverable data without inspection.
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

- Explore selective sync and history indexing before redesigning the backend.
- Consider content-defined chunking or compression variants only with a versioned protocol and documented breaking changes; backwards compatibility/migration tooling is only added if requested.
- A separate encrypted format could use an established audited construction/library, but encryption is not part of v2 and must not be added through custom primitives.
- Large logical uploads may need a staging protocol across multiple commits to respect host push limits. Define reader visibility and cleanup before implementing it.
