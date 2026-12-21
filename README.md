# GitDrive

A Windows x64 desktop preview that synchronizes an ordinary folder with a Git repository. The folder contains your original files. Git metadata, manifests and large-file archive parts live in a separate private cache.

**Implemented:** automatic add/edit/delete synchronization, downloads from other devices, conflict copies, offline retry, streaming compression and splitting, integrity verification, pause/resume, a tray icon, and a WPF settings/activity window. The portable core is separate from the Windows interface.

**Preview boundaries:** files are fully downloaded; this is a folder, not a virtual filesystem or files-on-demand provider. There is no installer, Explorer overlay, version-history UI, mobile application, or built-in account login yet. Use a test folder and a dedicated storage branch while evaluating it. The current implementation has been tested with local Git remotes; hosted authentication requires manual validation with your account.

## Run

The generated portable Windows x64 build is in `artifacts/win-x64/GitDrive.Desktop.exe` after publishing. Install **Git for Windows**, including Git Credential Manager, before connecting. The self-contained publish includes .NET; a development build requires the .NET 10 Desktop Runtime.

1. Create a private repository on your preferred Git host. Leave the `gitdrive` branch empty, or use an existing GitDrive storage branch. Keep application source code on a different branch or repository.
2. Authenticate with Git Credential Manager or your SSH agent from a terminal first. The background sync process does not open credential prompts. GitDrive accepts HTTPS and SSH Git remotes and never asks you to paste a token into its settings. See [GitHub's GCM setup](https://docs.github.com/en/get-started/git-basics/caching-your-github-credentials-in-git).
3. Open `GitDrive.Desktop.exe`, enter the remote, storage branch and local folder, then choose **Connect and start**.
4. Add, change or remove files in the folder. Changes are batched, committed and pushed automatically. Other devices using the same storage branch download changes on their next pass.
5. Closing the window keeps the application in the tray. Choose **Quit** in its tray menu to exit. Open the window to pause or resume syncing.

An initial folder can contain files; they will be uploaded. If an initial remote has different content under the same name, both versions are preserved. Edits made offline remain in the local folder and are synchronized when the remote is reachable again. Local offline commits are not queued independently of a successful remote refresh in this version.

Settings, the private checkout and the last applied baseline are under `%LOCALAPPDATA%\GitDrive`. Once connected, the folder/repository/branch identity is locked to the profile to prevent accidental rebinding of deletion history. Multiple profiles are available through separate application data directories:

```powershell
.\GitDrive.Desktop.exe --data-dir "C:\Users\you\AppData\Local\GitDrive-Work"
.\GitDrive.Desktop.exe --background
.\GitDrive.Desktop.exe --no-start
```

`--background` hides the window after launching and resumes a saved profile; it does not install a Windows login task. `--no-start` opens settings without starting synchronization.

## Large files

| Original file size | Repository representation | Visible folder |
| --- | --- | --- |
| Up to and including 80,000,000 bytes | One raw content object | Original file |
| Above 80,000,000 bytes | One gzip stream, split into parts of at most 50,000,000 bytes each | Original file |

MB means decimal bytes. Compression happens **before** splitting. Already-compressed and random files may grow slightly, but the stored part size still stays within 50 MB. Parts form one gzip stream when concatenated in numeric order; they are not individually extractable archives. The app restores the complete file automatically and checks stored-part and original-file SHA-256 values.

Splitting does not remove hosting quotas. Git retains historical binary content after edits and deletions, and large pushes can still be rejected. Check your provider's [GitHub repository limits](https://docs.github.com/en/repositories/creating-and-managing-repositories/repository-limits) or [GitLab storage limits](https://docs.gitlab.com/user/storage_usage_quotas/). GitDrive does not use Git LFS, bypass provider quotas or automatically rewrite history.

## Build and verify

Install the [.NET 10 x64 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Git for Windows. No third-party NuGet packages are needed for the source projects. `global.json` selects .NET 10.0.405 or a later installed .NET 10 feature band.

```powershell
.\scripts\build.ps1
.\scripts\test.ps1
.\scripts\publish.ps1
```

The scripts also recognize an SDK installed in `.tools/dotnet-<global.json version>` or `.tools/dotnet`. Publishing restores the official Windows runtime packages and needs network access the first time. `test.ps1` runs a dependency-free executable test suite, rather than `dotnet test`. Tests use disposable local bare repositories and actual 80 MB files; they never access a hosting account. A UI smoke render is available with `GitDrive.Desktop.exe --smoke-test <absolute-output.png>`; it does not start synchronization.

## Design and reproduction

Start with [the regeneration specification](docs/REGENERATE.md), then read [the architecture](docs/ARCHITECTURE.md), [the storage protocol](docs/STORAGE_FORMAT.md), [the implementation decisions](docs/DECISIONS.md), [the validation record](docs/VALIDATION.md) and [the roadmap](docs/ROADMAP.md). Future contributors must keep those files aligned with behavior. Repository working instructions are in [AGENTS.md](AGENTS.md).

Only file contents and paths are synchronized. Empty directories, timestamps, ACLs, NTFS alternate streams, symlinks, junctions and cloud placeholders are outside format v1. Locked, unreadable, unsupported or ambiguous paths stop the pass and show an error instead of being treated as deletions. The sync folder must be a separate local folder, outside other cloud providers and the private cache. File names must be compatible with Windows. Case-only renames and file/directory conflicts can require manual resolution.

Confidentiality depends on repository access and the transport. Content and filenames are not end-to-end encrypted. SHA-256 is used for integrity and content identity, not secrecy. Deleting a file from GitDrive removes it from the latest snapshot; past Git commits still contain it.

License: [GNU GPL v3](LICENSE), preserving the repository's existing license.
