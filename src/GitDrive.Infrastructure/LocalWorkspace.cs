using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed class LocalWorkspace : IRecoveryWorkspace, IIncrementalWorkspace, IDeferredScan
{
    private readonly SyncFilter? filter;
    internal SyncMonitor? Monitor { get; init; }
    internal BackupFolder[] Sources { get; init; } = [];
    internal bool PreserveExtras { get; init; }
    public string ResolveSource(string relative)
    {
        foreach (var source in Sources)
            if (relative.StartsWith(source.Alias + "/", StringComparison.Ordinal))
                return PathRules.Resolve(source.Folder, relative[(source.Alias.Length + 1)..]);
        return PathRules.Resolve(Root, relative);
    }

    public string Root { get; }
    public LocalWorkspace(string root, bool createIfMissing = false, SyncFilter? filter = null)
    {
        this.filter = filter;
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        SafeFileSystem.RejectReparsePoints(Root);
        if (!Directory.Exists(Root))
        {
            if (!createIfMissing) throw new DirectoryNotFoundException("The sync folder is missing. Restore it before resuming synchronization.");
            Directory.CreateDirectory(Root);
        }
    }

    internal PerformanceOptions Performance { get; init; } = new();
    internal Func<bool>? ConservePower { get; set; }
    internal ScanReport? LastScan { get; private set; }
    internal bool AllowDeferral { get; init; }
    private readonly List<FileIssueException> deferred = [];
    public IReadOnlyList<FileIssueException> Deferred => deferred;
    internal HashCache? Cache { get; init; }
    public void Invalidate(string? relative) => Cache?.Invalidate(relative);

    public Task<IReadOnlyDictionary<string, Fingerprint>> ScanAsync(CancellationToken cancellationToken) =>
        ScanCoreAsync(null, null, cancellationToken);

    public async Task<IReadOnlyDictionary<string, Fingerprint>> ScanForSyncAsync(Manifest baseline, Manifest remote, bool full, CancellationToken token)
    {
        deferred.Clear();
        if (Cache is not null) await Cache.BeginAsync(full, token);
        var start = System.Diagnostics.Stopwatch.StartNew();
        var workers = Performance.Workers(ConservePower?.Invoke() == true);
        var scan = await ScanCoreAsync(baseline, remote, token, workers);
        LastScan = new(scan.Count, scan.Values.Sum(v => v.Length), Cache?.Hits ?? 0, workers, start.Elapsed, full);
        return scan;
    }

    private async Task<IReadOnlyDictionary<string, Fingerprint>> ScanCoreAsync(Manifest? baseline, Manifest? remote, CancellationToken cancellationToken, int workers = 1)
    {
        var stamps = new Dictionary<string, HashCache.Stamp>(StringComparer.Ordinal);
        if (!Directory.Exists(Root)) throw new DirectoryNotFoundException("The sync folder is unavailable. Restore its location before retrying.");
        SafeFileSystem.RejectReparsePoints(Root);
        var result = new SortedDictionary<string, Fingerprint>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = false };
        var directories = new Stack<(string Path, string Prefix)>();
        directories.Push((Root, ""));
        foreach (var source in Sources)
        {
            SafeFileSystem.RejectReparsePoints(source.Folder);
            directories.Push((source.Folder, source.Alias + "/"));
        }
        IEnumerable<(string Path, string Relative)> Enumerate()
        {
            while (directories.TryPop(out var item))
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(item.Path, "*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) throw new FileIssueException(item.Prefix + Path.GetFileName(path), "Unsupported link or placeholder", "Use a regular file or folder");
                    if ((attributes & FileAttributes.Directory) == 0 && Path.GetFileName(path).StartsWith(PathRules.TemporaryPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var relative = item.Prefix + Path.GetFileName(path);
                    if (item.Prefix.Length == 0 && Sources.Any(s => s.Alias.Equals(relative, StringComparison.OrdinalIgnoreCase)))
                        throw new IOException($"Backup name conflicts with the primary folder: {relative}");
                    if ((attributes & FileAttributes.Directory) != 0 ? filter?.SkipDirectory(relative) == true : filter?.Excludes(relative) == true) continue;
                    try { PathRules.Validate(relative); }
                    catch (InvalidDataException ex) { throw new FileIssueException(relative, "Unsupported path", "Shorten or rename the file for Windows", ex); }
                    if ((attributes & FileAttributes.Directory) != 0) directories.Push((path, relative + "/"));
                    else yield return (path, relative);
                }
            }
        }
        await Parallel.ForEachAsync(Enumerate(), new ParallelOptions
        {
            MaxDegreeOfParallelism = workers, CancellationToken = cancellationToken
        }, async (file, token) =>
        {
            var (path, relative) = file;
            token.ThrowIfCancellationRequested();
            try
            {
                var before = new FileInfo(path);
                var length = before.Length;
                var write = before.LastWriteTimeUtc;
                if (OperatingSystem.IsWindows())
                {
                    await SafeFileSystem.RetrySharingViolationAsync(() =>
                    {
                        using var handle = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                        VisibleFile.Check(handle, relative);
                    }, token);
                }
                if (baseline is not null && Cache is not null)
                {
                    var previous = baseline.Files.GetValueOrDefault(relative)?.Fingerprint;
                    var agreed = remote!.Files.GetValueOrDefault(relative)?.Fingerprint == previous ? previous : null;
                    var stamp = await Cache.ReadAsync(path, relative, agreed, token);
                    lock (result)
                    {
                        stamps.Add(relative, stamp);
                        result.Add(relative, stamp.Hash);
                    }
                }
                else
                {
                    var hash = await Hashing.FileAsync(path, token);
                    lock (result) result.Add(relative, hash);
                }
                before.Refresh();
                if (!before.Exists || before.Length != length || before.LastWriteTimeUtc != write)
                    throw new FileIssueException(relative, "File still changing", "Wait for the copy to finish");
            }
            catch (Exception ex) when (SafeFileSystem.SharingError(ex))
            {
                var issue = new FileIssueException(relative, "File busy or inaccessible", "Close the editor or check permissions", ex);
                if (!AllowDeferral || (ex.HResult & 65535) is not (32 or 33) || baseline == null ||
                    !baseline.Files.TryGetValue(relative, out var old) || remote!.Files.GetValueOrDefault(relative)?.Fingerprint != old.Fingerprint)
                    throw issue;
                lock (result)
                {
                    result.Add(relative, old.Fingerprint);
                    deferred.Add(issue);
                }
            }
        });
        if (baseline is not null && Cache is not null) await Cache.SaveAsync(stamps, cancellationToken);
        return result;
    }

    public void ValidateExport(string path) => SafeFileSystem.RejectReparsePoints(path);

    internal string? BackupRoot { get; init; }
    public async Task<string?> BackupAsync(IEnumerable<string> paths, IReadOnlyDictionary<string, Fingerprint> expected, CancellationToken token)
    {
        var requested = paths.ToArray();
        if (requested.Length > 0 && BackupRoot != null)
            new SyncJournal(BackupRoot, Root).CheckSpace(requested.Select(p => new PendingChange("Download", p, expected[p].Length)).ToArray());
        string? backup = null;
        foreach (var path in requested)
        {
            backup ??= Path.Combine(BackupRoot ?? throw new IOException("Missing recovery backup root."), Guid.NewGuid().ToString("N"));
            var source = PathRules.Resolve(Root, path);
            var destination = PathRules.Resolve(backup, path);
            SafeFileSystem.RejectReparsePoints(source);
            SafeFileSystem.RejectReparsePoints(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using (var input = File.OpenRead(source))
            await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await input.CopyToAsync(output, token);
                output.Flush(true);
            }
            if (await Hashing.FileAsync(destination, token) != expected[path])
                throw new IOException($"Backup verification failed for {path}.");
        }
        if (backup != null) await BackupRetention.RegisterAsync(backup, requested, expected, token);
        return backup;
    }

    public Task ApplyAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, CancellationToken cancellationToken) =>
        ApplySelectedAsync(desired, expected, content, null, cancellationToken);

    public async Task ApplySelectedAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, IReadOnlySet<string>? selected, CancellationToken cancellationToken)
    {
        desired.Validate();
        var staged = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            // Validate and stage every incoming file before removing or replacing any user content.
            foreach (var (relative, entry) in desired.Files)
            {
                if (selected is not null && !selected.Contains(relative)) continue;
                if (expected.GetValueOrDefault(relative) == entry.Fingerprint) continue;
                var temporary = Path.Combine(Root, PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
                staged.Add(relative, temporary);
                Monitor?.Report(new("Restoring download", relative, 0, entry.Length));
                await content.RestoreAsync(entry, temporary, cancellationToken);
            }
            if (Cache is not null && selected is null && staged.Count == 0 && expected.Count == desired.Files.Count)
                return; // No user file mutation. Watcher events and periodic full scans catch edits during publication.
            var current = await ScanAsync(cancellationToken);
            if (current.Count != expected.Count || current.Any(pair => expected.GetValueOrDefault(pair.Key) != pair.Value))
                throw new IOException("Local files changed during synchronization. Retrying will preserve those edits.");

            foreach (var (relative, fingerprint) in expected)
            {
                if (selected is not null && !selected.Contains(relative)) continue;
                if (PreserveExtras || desired.Files.ContainsKey(relative)) continue;
                await GuardedMutationAsync(relative, fingerprint, null, cancellationToken);
                RemoveEmptyParents(Path.GetDirectoryName(PathRules.Resolve(Root, relative))!);
            }
            foreach (var (relative, temporary) in staged)
                await GuardedMutationAsync(relative, expected.GetValueOrDefault(relative), temporary, cancellationToken);
        }
        finally
        {
            foreach (var temporary in staged.Values)
                if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    internal async Task GuardedMutationAsync(string relative, Fingerprint? expected, string? replacement, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await TryMutationAsync(relative, expected, replacement, cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < 4 && SafeFileSystem.SharingError(ex))
            {
                await Task.Delay(100 << attempt, cancellationToken);
            }
        }
    }

    private async Task TryMutationAsync(string relative, Fingerprint? expected, string? replacement, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var destination = PathRules.Resolve(Root, relative);
        SafeFileSystem.RejectReparsePoints(destination);
        FileStream? held = null;
        try
        {
            if (expected is not null)
            {
                // Deny writes during the final compare/rename; permit atomic replacement on Windows.
                held = new(destination, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 128 * 1024, FileOptions.Asynchronous);
                VisibleFile.Check(held, relative);
                if (await Hashing.StreamAsync(held, cancellationToken) != expected)
                    throw new IOException($"A file changed before replacement: {relative}");
            }
            if (replacement is null) File.Delete(destination);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (Directory.Exists(destination)) throw new IOException($"A directory blocks an incoming file: {relative}");
                if (expected is not null) File.Replace(replacement, destination, destinationBackupFileName: null);
                else File.Move(replacement, destination, overwrite: false);
            }
        }
        finally { if (held is not null) await held.DisposeAsync(); }
    }

    private void RemoveEmptyParents(string directory)
    {
        while (!string.Equals(directory, Root, StringComparison.OrdinalIgnoreCase))
        {
            SafeFileSystem.RejectReparsePoints(directory);
            if (!Directory.Exists(directory) || Directory.EnumerateFileSystemEntries(directory).Any()) return;
            Directory.Delete(directory);
            directory = Path.GetDirectoryName(directory)!;
        }
    }
}
