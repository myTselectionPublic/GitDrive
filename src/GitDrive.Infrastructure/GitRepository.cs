using System.Diagnostics;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

/// <summary>Git CLI adapter. Every destructive Git operation is confined to an owned, private cache.</summary>
public sealed partial class GitRepository(string root, string remoteUrl, string branch, string? gitUsername = null, ObjectStore? contentStore = null, string? credentialProvider = null) : ISyncRepository, IRepositoryMaintenance, IHistoryRepository
{
    internal RunRules? Limits { get; init; }
    internal SyncMonitor? Monitor { get; init; }

    private async Task<string> ReadProgressAsync(StreamReader reader, CancellationToken token)
    {
        var errors = new System.Text.StringBuilder();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (await reader.ReadLineAsync(token) is string line)
        {
            var progress = System.Text.RegularExpressions.Regex.Match(line,
                @"^(Receiving|Writing) objects:\s*(\d+)% \((\d+)/(\d+)\)(?:, [^|]+\| ([\d.]+ [KMGT]?i?B/s))?");
            if (!progress.Success)
            {
                if (errors.Length < 32000) errors.AppendLine(line);
                continue;
            }
            if (!long.TryParse(progress.Groups[3].Value, out var done) || !long.TryParse(progress.Groups[4].Value, out var total)) continue;
            Monitor?.Report(new(progress.Groups[1].Value == "Receiving" ? "Downloading Git objects" : "Uploading Git objects",
                Done: done, Total: total, NetworkRate: progress.Groups[5].Value,
                SecondsLeft: done > 0 ? watch.Elapsed.TotalSeconds * (total - done) / done : null));
        }
        return errors.ToString();
    }

    internal FileStream? ProfileLease { get; init; }
    private string OwnerIdentity => $"gitdrive-cache-v1\n{remoteUrl}\n{branch}\n";
    // A verified, immutable Git blob can recur under multiple paths on event passes.
    private Dictionary<string, Fingerprint> verifiedBlobs = new(StringComparer.Ordinal);
    private bool initialized;
    private bool refreshed;
    private string? remoteHead;
    private readonly ObjectStore content = contentStore ?? new(root, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(root))!, "staging"));

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (initialized) return;
        if (string.IsNullOrWhiteSpace(remoteUrl) || remoteUrl.StartsWith('-') || remoteUrl.Contains('\n') || remoteUrl.Contains('\r'))
            throw new ArgumentException("Invalid repository address.");
        if (string.IsNullOrWhiteSpace(branch) || branch.StartsWith('-')) throw new ArgumentException("Invalid branch.");
        SafeFileSystem.RejectReparsePoints(root);
        var ownerPath = root + ".owner";
        var identity = OwnerIdentity;
        if (File.Exists(ownerPath))
        {
            SafeFileSystem.RejectReparsePoints(ownerPath);
            if (await File.ReadAllTextAsync(ownerPath, cancellationToken) != identity)
                throw new IOException("This cache belongs to another repository or branch. Use a new profile.");
        }
        else
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("Refusing to use a nonempty directory as a private Git cache.");
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(ownerPath, identity, cancellationToken);
        }
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(root)!, "disabled-hooks"));
        await RunAsync(["check-ref-format", "--branch", branch], cancellationToken);
        SafeFileSystem.RejectReparsePoints(Path.Combine(root, ".git"));
        if (!Directory.Exists(Path.Combine(root, ".git")))
            await RunAsync(["init", "--initial-branch", branch], cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, ".git", "info", "attributes"), "* -text -filter -ident -eol -working-tree-encoding\n", cancellationToken);
        await RunAsync(["config", "user.name", "GitDrive"], cancellationToken);
        await RunAsync(["config", "user.email", "gitdrive@localhost"], cancellationToken);
        if (credentialProvider != "codeberg" && !string.IsNullOrEmpty(gitUsername))
            await RunAsync(["config", "--local", "credential.username", gitUsername], cancellationToken);
        else
        {
            var cleared = await RunAsync(["config", "--local", "--unset-all", "credential.username"], cancellationToken, allowFailure: true);
            if (cleared.Code is not (0 or 5)) throw new IOException("Could not reset the private cache's Git account selection.");
        }
        var existing = await RunAsync(["remote", "get-url", "origin"], cancellationToken, allowFailure: true);
        await RunAsync(existing.Code == 0 ? ["remote", "set-url", "origin", remoteUrl] : ["remote", "add", "origin", remoteUrl], cancellationToken);
        initialized = true;
    }

    private async Task CheckIndexLockAsync(CancellationToken token)
    {
        var path = Path.Combine(root, ".git", "index.lock");
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path)) return;
        const string busy = "The private Git index is locked. Let other Git operations finish, then retry sync. GitDrive can set aside an abandoned Windows lock after 30 seconds.";
        // Only a live, exclusively leased Windows profile can quarantine an orphan.
        // Never infer that a lock is abandoned from its age alone.
        if (!OperatingSystem.IsWindows() || ProfileLease is not { CanWrite: true } lease ||
            !Path.GetFullPath(root).Equals(Path.Combine(Path.GetDirectoryName(lease.Name)!, "repository"), StringComparison.OrdinalIgnoreCase))
            throw new IOException(busy);
        var owner = root + ".owner";
        SafeFileSystem.RejectReparsePoints(owner);
        if (await File.ReadAllTextAsync(owner, token) != OwnerIdentity)
            throw new IOException("Cannot recover the index lock because the private cache ownership changed.");
        token.ThrowIfCancellationRequested();
        try
        {
            // Deny readers and writers through the rename. A sharing violation leaves the lock intact.
            using var guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Delete);
            var written = File.GetLastWriteTimeUtc(guard.SafeFileHandle);
            if (written > DateTime.UtcNow.AddSeconds(-30))
                throw new IOException(busy);
            var git = Process.GetProcessesByName("git");
            try
            {
                // Git can briefly close a lock before committing it. A process started
                // after the last write cannot be the original writer.
                foreach (var candidate in git)
                {
                    try
                    {
                        if (candidate.StartTime.ToUniversalTime() <= written) throw new IOException(busy);
                    }
                    catch (InvalidOperationException) when (candidate.HasExited) { }
                    catch (System.ComponentModel.Win32Exception ex)
                    {
                        if (!candidate.HasExited) throw new IOException(busy, ex);
                    }
                }
            }
            finally { foreach (var process in git) process.Dispose(); }
            SafeFileSystem.RejectReparsePoints(path);
            token.ThrowIfCancellationRequested();
            File.Move(path, path + ".orphan-" + Guid.NewGuid().ToString("N"));
        }
        catch (FileNotFoundException) when (!File.Exists(path)) { } // Git already released it.
        catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33) { throw new IOException(busy, ex); }
    }

    public async Task<Manifest> RefreshAsync(CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken);
        await CheckIndexLockAsync(cancellationToken);
        if (BrowserData != null) return await RefreshBrowserAsync(cancellationToken);
        previousMap = null;
        var exists = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], cancellationToken);
        if (string.IsNullOrWhiteSpace(exists.Output))
        {
            // Discard only private unpublished Git metadata. The visible folder remains authoritative.
            await RunAsync(["symbolic-ref", "HEAD", $"refs/heads/{branch}"], cancellationToken);
            await RunAsync(["update-ref", "-d", $"refs/heads/{branch}"], cancellationToken);
            await RunAsync(["read-tree", "--empty"], cancellationToken);
            ClearUnwantedFiles([]);
            remoteHead = null;
            refreshed = true;
            return new() { IsUninitialized = true };
        }
        await RunAsync(["fetch", "--progress", "--no-tags", "--no-recurse-submodules", "origin", $"refs/heads/{branch}"], cancellationToken);
        var tree = await RunAsync(["ls-tree", "-r", "-z", "FETCH_HEAD"], cancellationToken);
        remoteHead = (await RunAsync(["rev-parse", "FETCH_HEAD"], cancellationToken)).Output.Trim();
        refreshed = true;
        if (tree.Output.Length == 0)
        {
            ClearUnwantedFiles([]);
            await RunAsync(["reset", "--hard", remoteHead], cancellationToken);
            return new() { IsUninitialized = true };
        }
        return await CheckoutAsync(remoteHead, tree.Output, cancellationToken);
    }

    private async Task<Manifest> CheckoutAsync(string revision, string treeOutput, CancellationToken cancellationToken)
    {
        if (Encryption != null) return await CheckoutVaultAsync(revision,treeOutput,cancellationToken);
        var version = RepositoryLayout.ValidateTree(treeOutput);
        var paths = treeOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(line => line[(line.IndexOf('\t') + 1)..]).ToHashSet(StringComparer.Ordinal);
        ClearUnwantedFiles(paths);
        await RunAsync(["reset", "--hard", revision], cancellationToken);
        var manifest = await JsonFiles.ReadAsync<Manifest>(Path.Combine(root, RepositoryLayout.ReadableManifest), cancellationToken);
        manifest.Validate();
        if (manifest.Version != version) throw new InvalidDataException("The manifest version does not match the repository layout.");
        var actual = new Manifest();
        foreach (var (path, entry) in manifest.Files)
        {
            if (entry.Encoding != "gzip" || paths.Contains(path)) continue;
            for (var i = 0; i < entry.Parts.Count; i++)
                if (!paths.Contains(RepositoryLayout.PartPath(entry, i))) throw new InvalidDataException($"Missing archive part for {path}.");
            actual.Files[path] = entry;
        }
        // Ordinary Git edits/adds/deletes are authoritative for readable files. Never trust stale raw hashes.
        var verified = new Dictionary<string, Fingerprint>(StringComparer.Ordinal);
        foreach (var line in treeOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = line.IndexOf('\t');
            var path = line[(tab + 1)..];
            if (path.StartsWith(".gitdrive/", StringComparison.Ordinal)) continue;
            var info = new FileInfo(PathRules.Resolve(root, path));
            var blob = $"{line[..tab]}:{info.Length}:{info.LastWriteTimeUtc.Ticks}:{path}";
            var fingerprint = Monitor?.Incremental == true && verifiedBlobs.TryGetValue(blob, out var known)
                ? known : await Hashing.FileAsync(PathRules.Resolve(root, path), cancellationToken);
            verified[blob] = fingerprint;
            if (fingerprint.Length > StorageFormat.CompressionThreshold)
                throw new InvalidDataException($"Raw file exceeds 80 MB: {path}. Add large files through GitDrive so they can be archived.");
            actual.Files[path] = new(fingerprint.Sha256, fingerprint.Length, "raw", [new(fingerprint.Length, fingerprint.Sha256)]) { RepositoryPath = path };
        }
        actual.Validate();
        verifiedBlobs = verified;
        return actual;
    }

    internal async Task VerifyObjectsAsync(CancellationToken token)
    {
        if (!refreshed || remoteHead is null) throw new IOException("Sync a storage branch before verification.");
        var result = await RunAsync(["fsck", "--full", "--no-dangling", remoteHead], token, allowFailure: true);
        if (result.Code != 0) throw new InvalidDataException("Git object verification failed. Check the private repository before resuming.");
    }

    public Task<bool> PublishAsync(Manifest manifest, CancellationToken cancellationToken) =>
        PublishSnapshotAsync(manifest, $"GitDrive: synchronize {manifest.Files.Count} file(s)", cancellationToken);

    private async Task<bool> PublishSnapshotAsync(Manifest manifest, string message, CancellationToken cancellationToken)
    {
        if (Encryption != null) message = "GitDrive: encrypted snapshot";
        await StageSnapshotAsync(manifest, cancellationToken);
        var difference = await RunAsync(["diff", "--cached", "--quiet"], cancellationToken, allowFailure: true);
        if (difference.Code == 0) return true;
        if (difference.Code != 1) throw new IOException("Could not inspect staged Git changes.");
        await RunAsync(["commit", "-m", message], cancellationToken);
        var pushed = await RunAsync(["push", "--progress", "--porcelain", "origin", $"HEAD:refs/heads/{branch}"], cancellationToken, allowFailure: true);
        if (pushed.Code == 0) return true;
        var detail = pushed.Output + pushed.Error;
        if (detail.Contains("[rejected]", StringComparison.OrdinalIgnoreCase) &&
            (detail.Contains("fetch first", StringComparison.OrdinalIgnoreCase) || detail.Contains("non-fast-forward", StringComparison.OrdinalIgnoreCase))) return false;
        throw new IOException(GitErrorMessages.Describe("push", remoteUrl, gitUsername, pushed.Error));
    }

    private async Task<string> StageSnapshotAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        manifest.Validate();
        if (Encryption != null) return await StageVaultAsync(manifest,cancellationToken);
        // Freeze all payloads outside the checkout before a layout change, rename or pruning.
        var frozen = new Dictionary<string, FileEntry>(StringComparer.Ordinal);
        foreach (var entry in manifest.Files.Values)
        {
            if (frozen.TryGetValue(entry.Sha256, out var previous))
            {
                if (!previous.Parts.SequenceEqual(entry.Parts)) throw new InvalidDataException("Conflicting representations of one payload.");
                continue;
            }
            await content.EnsureCachedAsync(entry, cancellationToken);
            frozen.Add(entry.Sha256, entry);
        }
        var keep = new HashSet<string>(StringComparer.Ordinal) { RepositoryLayout.ReadableManifest, RepositoryLayout.RecoveryGuide, RepositoryLayout.RecoveryScript };
        foreach (var (path, entry) in manifest.Files)
        {
            if (entry.Encoding == "raw") keep.Add(path);
            else for (var i = 0; i < entry.Parts.Count; i++) keep.Add(RepositoryLayout.PartPath(entry, i));
        }
        // Move only within the owned checkout. The frozen copy survives path swaps or interruption.
        foreach (var (path, entry) in manifest.Files)
        {
            if (entry.Encoding != "raw" || entry.RepositoryPath is not string old || keep.Contains(old)) continue;
            var from = PathRules.Resolve(root, old);
            var to = PathRules.Resolve(root, path);
            SafeFileSystem.RejectReparsePoints(from);
            SafeFileSystem.RejectReparsePoints(to);
            if (File.Exists(from) && !Path.Exists(to) && Directory.Exists(Path.GetDirectoryName(to)))
                File.Move(from, to);
        }
        ClearUnwantedFiles(keep);
        var archives = new HashSet<string>();
        foreach (var (path, entry) in manifest.Files)
            if (entry.Encoding == "raw" || archives.Add(entry.Sha256))
                await content.CopyToRepositoryAsync(path, entry, cancellationToken, frozen: true);
        await JsonFiles.WriteAsync(Path.Combine(root, RepositoryLayout.ReadableManifest), manifest, cancellationToken);
        await WriteRecoveryResourceAsync("RECOVERY.md", RepositoryLayout.RecoveryGuide, cancellationToken);
        await WriteRecoveryResourceAsync("restore.ps1", RepositoryLayout.RecoveryScript, cancellationToken);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            // On case-insensitive volumes Git may retain the prior index spelling.
            if (attempt != 0) await RunAsync(["read-tree", "--empty"], cancellationToken);
            await RunAsync(["add", "--force", "--all", "--", "."], cancellationToken);
            var tree = (await RunAsync(["write-tree"], cancellationToken)).Output.Trim();
            var listing = (await RunAsync(["ls-tree", "-r", "-z", tree], cancellationToken)).Output;
            if (RepositoryLayout.ValidateTree(listing) != manifest.Version) break;
            if (keep.SetEquals(listing.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line[(line.IndexOf('\t') + 1)..]))) return tree;
        }
        throw new InvalidDataException("Staged paths do not match the manifest. Check case and directory names.");
    }

    public async Task<HistoryCommit> PrepareHistoryResetAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        if (!refreshed) throw new InvalidOperationException("Refresh the repository before preparing a history reset.");
        var tree = await StageSnapshotAsync(manifest, cancellationToken);
        var count = remoteHead is null ? 0 : int.Parse((await RunAsync(["rev-list", "--count", remoteHead], cancellationToken)).Output.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        // commit-tree without -p produces a parentless commit; preparation never pushes it.
        var commit = (await RunAsync(["commit-tree", tree, "-m", "GitDrive: keep current files, remove previous history"], cancellationToken)).Output.Trim();
        return new(remoteUrl, branch, remoteHead, commit, count);
    }

    public async Task ApplyHistoryResetAsync(HistoryCommit commit, CancellationToken cancellationToken)
    {
        if (commit.RemoteUrl != remoteUrl || commit.Branch != branch || commit.RootCommit.Length is not (40 or 64) || !commit.RootCommit.All(Uri.IsHexDigit))
            throw new ArgumentException("The reviewed snapshot belongs to a different repository or branch.");
        var lease = $"--force-with-lease=refs/heads/{branch}:{commit.ExpectedHead ?? ""}";
        var result = await RunAsync(["push", "--progress", "--porcelain", lease, "origin", $"{commit.RootCommit}:refs/heads/{branch}"], cancellationToken, allowFailure: true);
        if (result.Code != 0)
        {
            var actual = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], cancellationToken, allowFailure: true);
            if (actual.Code != 0 || !actual.Output.StartsWith(commit.RootCommit + "\t", StringComparison.Ordinal))
                throw new IOException("History reset was rejected or could not be confirmed. The remote may have changed, or branch protection may forbid rewriting it. Refresh and review a new snapshot before retrying.");
        }
        await RunAsync(["update-ref", $"refs/heads/{branch}", commit.RootCommit], cancellationToken);
        await RunAsync(["reset", "--hard", commit.RootCommit], cancellationToken);
        remoteHead = commit.RootCommit;
    }

    private void ClearUnwantedFiles(HashSet<string> keep)
    {
        SafeFileSystem.RejectReparsePoints(root);
        foreach (var relative in RepositoryLayout.EnumerateFiles(root))
            if (!keep.Contains(relative)) File.Delete(PathRules.Resolve(root, relative));
        RepositoryLayout.RemoveEmptyDirectories(root);
    }

    private async Task WriteRecoveryResourceAsync(string name, string relative, CancellationToken cancellationToken)
    {
        await using var resource = typeof(GitRepository).Assembly.GetManifestResourceStream("GitDrive.Recovery." + name)
            ?? throw new InvalidOperationException("Missing recovery resource.");
        using var reader = new StreamReader(resource);
        await File.WriteAllTextAsync(PathRules.Resolve(root, relative), await reader.ReadToEndAsync(cancellationToken), cancellationToken);
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(string[] arguments, CancellationToken cancellationToken, bool allowFailure = false)
    {
        if (Path.IsPathFullyQualified(remoteUrl) && arguments[0] is "fetch" or "push" or "ls-remote") SyncProfile.CheckBare(remoteUrl);
        var start = new ProcessStartInfo(NativeTools.Executable("git"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        await using var limiter = arguments[0] is "fetch" or "push" or "ls-remote" &&
            Limits is { } limits && (limits.UploadKiB > 0 || limits.DownloadKiB > 0)
            ? new TransferLimiter(new Uri(remoteUrl), limits) : null;
        if (limiter != null)
        {
            if (new[] { "https_proxy", "HTTPS_PROXY", "ALL_PROXY", "all_proxy" }.Any(k => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(k))))
                throw new IOException("Direct HTTPS limits cannot be combined with a system proxy. Set both limits to zero.");
            start.Environment.Remove("NO_PROXY");
            start.Environment.Remove("no_proxy");
            foreach (var item in new[] { "-c", "http.proxy=" + limiter.Address, "-c", "remote.origin.proxy=" + limiter.Address })
                start.ArgumentList.Add(item);
        }
        var hooks = Path.Combine(Path.GetDirectoryName(root)!, "disabled-hooks");
        foreach (var argument in new[] { "-c", $"core.hooksPath={hooks}", "-c", "core.autocrlf=false", "-c", "core.longpaths=true", "-c", "commit.gpgsign=false", "-c", "core.fsmonitor=false", "-c", "gc.auto=0", "-c", "protocol.ext.allow=never" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        NativeTools.ConfigureEnvironment(start);
        foreach (var variable in new[] { "GIT_INDEX_FILE", "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR" })
            start.Environment.Remove(variable);
        cancellationToken.ThrowIfCancellationRequested();
        if (credentialProvider is not null)
        {
            var dataDirectory = Path.GetDirectoryName(Path.GetFullPath(root))!;
            ProviderCli.ConfigureGitCredentials(start, BrowserData ?? dataDirectory, credentialProvider, remoteUrl);
        }
        start.Environment["LC_ALL"] = "C";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception exception) { throw new IOException("Git could not start. Extract the complete GitDrive package, including its tools folder. Source builds require Git for Windows.", exception); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(limiter == null ? TimeSpan.FromMinutes(2) : TimeSpan.FromHours(24));
        var writesIndex = arguments[0] is "reset" or "read-tree" or "add" or "commit" or "write-tree";
        using var drain = new CancellationTokenSource();
        var output = process.StandardOutput.ReadToEndAsync(drain.Token);
        var error = arguments[0] is "fetch" or "push"
            ? ReadProgressAsync(process.StandardError, drain.Token) : process.StandardError.ReadToEndAsync(drain.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            await Task.WhenAll(output, error).WaitAsync(deadline.Token);
            var result = (Code: process.ExitCode, Output: await output, Error: await error);
            if (!allowFailure && result.Code != 0) throw new IOException(GitErrorMessages.Describe(arguments[0], remoteUrl, gitUsername, result.Error));
            return result;
        }
        catch (OperationCanceledException)
        {
            // Allow local index writers to finish their atomic rename when pausing or quitting.
            if (writesIndex && !process.HasExited)
            {
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await process.WaitForExitAsync(grace.Token); }
                catch (OperationCanceledException) when (grace.IsCancellationRequested) { }
            }
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
            await process.WaitForExitAsync(CancellationToken.None);
            await drain.CancelAsync();
            try { await Task.WhenAll(output, error); } catch (OperationCanceledException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException($"Git {arguments[0]} timed out. Check network connectivity and authentication.");
        }
        finally
        {
            if (credentialProvider is not null)
                ProviderCli.CheckCredentialFiles(Path.GetDirectoryName(Path.GetFullPath(root))!, credentialProvider);
        }
    }

}
