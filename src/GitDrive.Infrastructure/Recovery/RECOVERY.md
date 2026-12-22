# Use this repository without GitDrive

[GitDrive](https://github.com/myTselectionPublic/GitDrive) is a portable Windows
app that syncs a local folder with a Git repository. It automatically commits
and pushes local changes, pulls updates from other devices and lets you
restore earlier versions from Git history.

## How files are stored

Files up to and including 80,000,000 bytes are ordinary files at their original
paths. Clone this branch, download it as a ZIP, or download individual files
from your Git host. These files can be opened immediately without GitDrive.

Only files larger than 80,000,000 bytes are compressed. Their original paths,
lengths and SHA-256 checksums are listed in `.gitdrive/manifest.json` under entries
whose `encoding` is `gzip`. Their numbered parts are stored as:

```
.gitdrive/archives/ORIGINAL_SHA256/content.gitdrive.gz.000001
.gitdrive/archives/ORIGINAL_SHA256/content.gitdrive.gz.000002
...
```

Each part is at most 50,000,000 bytes. Concatenating the parts in numeric order
produces a standard gzip file. The parts are fragments of one gzip stream;
they are not independent gzip archives. The six-digit suffix and reserved
`.gitdrive` directory distinguish them from ordinary user files.

## Recover everything with built-in PowerShell

This repository includes a standalone recovery script. It uses standard .NET
and PowerShell only; GitDrive and the .NET 10 runtime are not required. Run it
from the downloaded/cloned repository, choosing an empty separate destination:

```powershell
powershell.exe -NoProfile -File .gitdrive\restore.ps1 -Destination C:\RecoveredGitDrive
```

PowerShell 7 can also run the script with `pwsh -File`. It copies ordinary files,
reassembles/decompresses large files, verifies part and original checksums, and
never overwrites existing output. A failed recovery may leave already recovered
files; choose another empty destination after fixing a corrupt/missing part.

## Recover one large file with standard gzip tools

Look up its original path and SHA-256 in the manifest, substitute the hash below,
and select the desired output filename:

```sh
cat .gitdrive/archives/ORIGINAL_SHA256/content.gitdrive.gz.[0-9][0-9][0-9][0-9][0-9][0-9] | gzip -dc > recovered-file.bin
```

Keep numeric part order, verify the original length and SHA-256 from the manifest,
and preserve the original extension when naming the recovered file.

## Editing files using ordinary Git

Adding, editing and removing ordinary files up to 80 MB with Git is supported.
GitDrive rescans their actual contents and refreshes the raw-file metadata on its
next sync. Add larger files through GitDrive to obtain the split representation.
Keep `.gitdrive` reserved for generated metadata and archives. Removing archive
parts alone is corruption, not a request to delete the logical large file.

This is protocol v2, used by GitDrive 1.0.0. Previous hashed-only layouts are not
supported and there is no migration tool. Start with a current-format or empty
storage branch and a fresh profile. Git history retains older file versions.
