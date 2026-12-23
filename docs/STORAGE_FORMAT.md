# GitDrive storage protocol v2

Version 1.23.0 keeps format v2. Writers may choose the gzip compression level, including stored blocks for already compressed media. The original SHA-256 identifies content. Individual part hashes describe the exact encoded representation in that snapshot. Reuse an existing representation for identical payloads within a snapshot. The strict 80,000,000-byte threshold and 50,000,000-byte archive part limit remain unchanged.

This is the normative repository layout for GitDrive 1.3.0, introduced in 1.0.0. Ordinary files keep
their original paths and bytes in Git; only large files use archive fragments.
The user explicitly removed the need for backwards compatibility or migration
tooling. Protocol v1 and its old baselines are unsupported. Start with an empty
or current-format storage branch. A fresh profile or explicit local
re-initialization can discard obsolete private state without migrating it.

## Branch layout

```text
Documents/report.docx                  # original ordinary file
Photos/photo.jpg                       # original ordinary file
manifest.json                          # can be an ordinary user file too
objects/readme.txt                     # can be an ordinary user folder
.gitdrive/
  manifest.json                        # logical namespace and archive metadata
  RECOVERY.md                          # recovery instructions, included in Git
  restore.ps1                          # standalone recovery, included in Git
  archives/
    <64-character original SHA-256>/
      content.gitdrive.gz.000001
      content.gitdrive.gz.000002
      ...
```

All entries are regular Git blobs with mode `100644`. Symlinks, executable modes
and submodules are rejected. Only the top-level `.gitdrive` name is reserved,
case-insensitively. Normal files can be named `README.md`, `manifest.json`,
`.gitignore`, `.gitattributes`, or live under `objects/`. The private checkout's
`.git/info/attributes` disables filters/encoding/newline conversion and staging
uses `git add --force --all` so user ignore rules cannot omit content. Ordinary
external Git clients retain their normal attribute and line-ending behavior.

No raw-content object copies are committed under `.gitdrive`. The application's
verified content cache is outside the checkout and never published. Git history
can retain older contents after files are updated or removed.

## Size, encoding and naming

| Original size | Repository representation |
| --- | --- |
| Up to and including 80,000,000 bytes | One ordinary file at its original path |
| Above 80,000,000 bytes | Gzip-compress the original, then split compressed output into parts of at most 50,000,000 bytes |

MB is decimal. Exactly 80 MB remains ordinary. Compression happens before
splitting, and incompressible files still obey the part cap. Writers normally
fill parts to 50 MB except the last remainder; readers also accept shorter valid
fragments. There is no trailing empty part at an exact boundary.

Concatenating the six-digit, one-based `content.gitdrive.gz.*` fragments in
numeric order produces a standard gzip stream. Individual fragments are not
independent gzip archives. The fixed prefix, suffix and reserved directory
distinguish them from ordinary user files. The synced folder continues to show
the original large file with its original name.

## Manifest

`.gitdrive/manifest.json` uses UTF-8, camelCase fields and ordinally ordered keys:

```json
{
  "format": "gitdrive",
  "version": 2,
  "files": {
    "Documents/example.txt": {
      "sha256": "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
      "length": 3,
      "encoding": "raw",
      "parts": [
        {
          "length": 3,
          "sha256": "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
        }
      ]
    }
  }
}
```

The example's original bytes `abc` (no newline) are in `Documents/example.txt`.
There is no archive or hashed copy of that file in the branch.

`format` must be `gitdrive` and `version` must be `2`. File keys are logical
relative paths. Each entry has the original `sha256` (64 lowercase hex digits),
original nonnegative 64-bit byte `length`, `encoding` (`raw` or `gzip`), and an
ordered nonempty `parts` array with each stored part's byte length and SHA-256.
A raw entry has one descriptor whose length/hash equal the ordinary file.
A gzip entry describes fragments under its original-content hash folder.
Entries sharing an original hash must agree on length, encoding and descriptors.
Runtime raw-file locators are never serialized or accepted from JSON.

Raw metadata is refreshed from actual tracked Git files on every fetch. Ordinary
Git adds/edits/deletes up to 80 MB work without editing the manifest. The manifest
is authoritative for archive entries. A normal file committed at an archived
file's exact original path takes precedence; the stale archive is pruned on the
next publish. Case/file-directory conflicts fail safely. Manually committed raw
files over 80 MB are rejected with an instruction to add them through GitDrive
for splitting.

## Recovery without GitDrive

Ordinary files work directly in a clone, a Git-host ZIP download or an individual
file download. The application is not needed to open them.

Every snapshot includes `.gitdrive/RECOVERY.md` and `.gitdrive/restore.ps1`.
The script runs on Windows PowerShell 5.1 or PowerShell 7 using standard .NET
APIs; it does not depend on GitDrive assemblies or .NET 10. It:

1. Requires an empty output folder separate from the repository.
2. Rejects traversal, unsupported names, symlinks/junctions and namespace collisions.
3. Copies actual ordinary files, including ordinary manual Git changes.
4. Verifies each fragment's stored length/hash and joins them in numeric order.
5. Bounds decompression to declared length and checks the original SHA-256.
6. Installs verified temporary files without overwriting existing output.

The included recovery guide also documents concatenation followed by standard
gzip decompression (`cat | gzip -dc`). A failed export can leave already
recovered files; it never replaces existing output or source files.

Checksums provide integrity/content identity, not secrecy or authentication of
a malicious repository writer. Access control and transport authentication are
provided by the Git host and existing credential infrastructure.

## Validation and version policy

Paths are relative, preserve Unicode spelling and use `/`. Reject traversal,
rooted paths, `.git` components, Windows device names, invalid/control characters,
empty components, trailing dots/spaces, case collisions and file/directory
prefix collisions. Components are at most 240 UTF-16 code units; paths are at
most 30,000. `.gitdrive-tmp-` is reserved for local temporary files.

The reader limits manifests to 200,000 logical files and 128,000,000 JSON bytes,
fragments to 100,000 per logical file, and the Git tree to 400,000 entries. Host
object/push/storage quotas still apply. Empty directories, timestamps, ACLs,
alternate data streams, symlinks and junctions are not stored.

Private `baseline.json` uses this versioned schema and means the last snapshot
both published and applied. Unknown/corrupt baselines stop sync for initialized
remotes. An absent branch or an existing commit with an empty Git tree has no
managed deletion history; the engine ignores stale baseline bytes and uploads
current local files against an empty comparison baseline. The in-memory
`IsUninitialized` marker is never read from or written into manifest JSON.
A valid zero-file manifest remains initialized and represents intentional
deletions. Explicit re-initialization archives old local state without reading
its format. Neither path interprets unsupported nonempty remote content.

Application 1.0.0 introduces protocol v2 because older applications cannot read
this layout. Protocol v1 readers/writers and migration tools are intentionally
absent, as requested. Historical v1 documentation/code remain in Git history.
Future incompatible protocol changes require a protocol-version increment,
an application MAJOR bump and clear documentation; compatibility tooling is
only added if requested. Never reinterpret an unsupported format as a new empty
repository or overwrite its contents.

## Optional branch history reset (application 1.1.0)

The snapshot schema and protocol version remain v2. A user-reviewed reset
publishes the reconciled current snapshot as a single parentless commit on
the configured storage branch. Normal sync never rewrites ancestry. Exact
branch-name confirmation, a matching local scan and an explicit observed-head
force-with-lease guard the operation. Failed concurrency/protection checks
require a fresh preview. Other branches/tags are preserved, and later sync
changes create new versions as usual.

This changes reachable history from that branch, not physical retention.
Other refs, clones, forks, provider caches and private maintenance backups may
retain old objects. No remote garbage collection, permanent deletion or
immediate quota reduction is guaranteed. Re-initialization only archives local
state; its subsequent ordinary synchronization does not rewrite remote history.

Application 1.2.0 adds provider-based repository creation without changing this
protocol. It creates an uninitialized private repository by default, then the
ordinary sync engine writes the first v2 snapshot to gitdrive. Provider account
metadata, settings and credential helpers stay outside the published tree.

Application 1.3.0 bundles native Git/GCM/SSH and provider tools beside the app.
This changes packaging only: no tool binaries, licenses or runtime metadata
are inserted into storage branches or visible synced folders. Protocol v2 and
the 80,000,000-byte / 50,000,000-byte boundaries remain unchanged.


Application 1.4.0 adds Windows startup, optional portable profile selection and Codeberg. All three are outside the storage protocol. Keep v2 and the existing file thresholds unchanged.


## GitDrive 1.5.0

Storage protocol v2 stays unchanged. All new settings, review state and recovery workspaces remain private to the profile. The 80 MB threshold and 50 MB part cap remain unchanged.


## GitDrive 1.6.0

Storage protocol v2 stays unchanged. All new settings, review state and recovery workspaces remain private to the profile. The 80 MB threshold and 50 MB part cap remain unchanged.

## gitdrive-age-v1

An encrypted branch contains .gitdrive/manifest.age and opaque .gitdrive/objects/<32 lowercase hex digits>/part-000000.bin streams plus public recovery instructions and script. The age-encrypted JSON has format gitdrive-age-v1, snapshot (logical v2), recipients (age X25519 public keys), and objects keyed by original SHA-256 with id and ordered parts (length and sha256). For each unique file concatenate logical v2 parts, encrypt once with age, then split at 50,000,000 bytes. Verify all hashes, authenticated EOF, encoding and lengths before installation. Only files strictly over 80,000,000 bytes use gzip before encryption. Reject mixed trees. Readable v2 stays unchanged. Use a fresh destination for conversion.

## 2.2 recipient sets

The age envelope and logical manifest remain unchanged. Serialize one to 32 distinct X25519 public keys in ordinal order. Encrypt each object and the manifest for the entire set. Compare the decrypted list with the local approved set before trusting any object or publishing updates. A single-key 2.1 reader rejects multi-key snapshots. Change the set by copying to a new repository with new ciphertext.
