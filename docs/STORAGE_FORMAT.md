# GitDrive storage protocol v1

This document is normative for the on-branch representation. Names, threshold comparisons, encoding and checksum scope are part of the compatibility contract. Local settings, locks and baseline files are implementation state, not published protocol files.

## Branch layout

```text
manifest.json
objects/
  <first 2 lowercase hex characters of original SHA-256>/
    <64-character original SHA-256>/
      part-000000.bin
      part-000001.bin
      ...
```

Parts use a zero-based, six-digit decimal index. All published entries are regular blobs with mode `100644`. No symlinks, Git submodules, `.gitattributes`, `.gitignore`, source files or hooks belong in a storage branch. Storage branches may coexist with unrelated source branches in the same repository.

Only objects referenced by the latest manifest are needed in the current tree. Old Git commits may reference old parts. Removing a part from the latest tree does not erase it from Git history.

## Manifest

JSON uses UTF-8 and camelCase property names. File keys are ordered ordinally when written. The empty snapshot is:

```json
{
  "format": "gitdrive",
  "version": 1,
  "files": {}
}
```

Example for a three-byte UTF-8 file containing `abc` (no newline):

```json
{
  "format": "gitdrive",
  "version": 1,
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

The content for that entry resides in `objects/ba/ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad/part-000000.bin`.

| Field | Meaning |
| --- | --- |
| `format` | Literal `gitdrive` |
| `version` | Integer `1`; unknown versions are rejected |
| `files` | Map from logical relative path to file entry; absent paths are absent files |
| `sha256` | Lowercase hexadecimal SHA-256 of the entire original, uncompressed content |
| `length` | Original byte length, nonnegative signed 64-bit integer |
| `encoding` | `raw` or `gzip` |
| `parts` | Ordered nonempty list of stored-part byte lengths and SHA-256 hashes |

Checksums detect corruption and identify content. They do not authenticate a malicious repository writer or provide confidentiality. GitDrive relies on the configured repository's access controls and normal Git transport authentication.

## Raw objects

If the original length is **less than or equal to 80,000,000 bytes**, `encoding` is `raw` and there is exactly one part. Its bytes, length and SHA-256 equal those of the original. A zero-byte file has one zero-byte part. Files in the 50–80 MB range stay raw, as requested; the 50 MB cap applies to compressed large-file parts.

## Compressed objects

If the original length is **greater than 80,000,000 bytes**, `encoding` is `gzip`:

1. Encode the entire original with a gzip stream (`GZipStream`, `CompressionLevel.Optimal` in the reference implementation).
2. Split the **compressed output stream** into contiguous parts of at most **50,000,000 bytes** each. Full parts have exactly that size. The last part contains the remainder; do not append an empty part at an exact boundary.
3. Store the length and SHA-256 of each actual part. Part checksums cover stored/compressed bytes, independent of the original checksum.

The ordered concatenation of the parts is a valid gzip stream. Individual pieces need not be valid independent archives. Compression output need not be smaller than the original. Readers must use the recorded part lengths/hashes and gzip semantics, rather than attempting to reproduce compression output from scratch.

Objects are keyed by original content hash and reused across filenames. Writers should reuse an existing valid descriptor for identical original content, including its recorded compressed representation. Changing a compressor must not overwrite an existing representation while retaining stale part descriptors elsewhere in the same manifest.

## Restoration

Resolve the original content hash into the fixed object directory. Never accept arbitrary repository file paths from part metadata. For each numeric part:

1. Require that it is an ordinary file and matches the declared stored length and SHA-256.
2. Concatenate verified parts in list order.
3. Copy raw bytes or decompress gzip into a temporary destination. Stop immediately if output exceeds the original declared length.
4. Require the exact final original length and SHA-256 before replacing any user-visible file.

Missing parts, checksum mismatches, malformed gzip, unsafe paths and unsupported versions abort the pass. Do not write a placeholder with incorrect bytes at the original name. Stage all changed incoming files before applying a pass's deletions.

## Logical namespace

- Paths are relative to the visible root, use `/`, and preserve their Unicode spelling. No case folding or Unicode normalization is applied to stored names.
- Components cannot be empty, `.` or `..`, contain Windows-invalid/control characters, exceed 240 UTF-16 code units, or end with a space/dot. Paths are limited to 30,000 UTF-16 code units in the reference reader.
- Reject Windows reserved device names, `.git` components, and the `.gitdrive-tmp-` prefix. The latter is reserved for local materialization and cannot be synchronized as user content.
- Validate case-insensitive uniqueness for Windows. A file cannot occupy an ancestor directory path of another file.
- Empty directories, filesystem permissions/ownership, timestamps, alternate streams, symlinks and junctions are not represented. Hard links are treated as independent file contents.
- An initial snapshot contains at most 200,000 file entries. The reference reader accepts at most 100,000 parts per file and JSON documents up to 128,000,000 bytes. It also bounds the Git tree entry count at 400,000; practical storage-host limits are much smaller.

## Versioning and migrations

Any incompatible change to interpretation, path rules, chunk addressing, encryption or compression choices needs an incremented protocol version and an explicit migration. Readers must never silently interpret an unknown version as an empty namespace. Migration should write a new commit/branch while preserving an export of original files and require interoperability tests. No migration tool is provided in v0.1.

Local `baseline.json` uses the same manifest shape as a convenient checkpoint. It means “last published and applied,” not necessarily the latest fetched or locally committed snapshot. Do not erase a corrupt baseline to make synchronization proceed: preserve it and recover with a separate profile/folder after inspecting the error.
