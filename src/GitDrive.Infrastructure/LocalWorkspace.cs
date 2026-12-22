using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed class LocalWorkspace : IRecoveryWorkspace
{
    private readonly SyncFilter? filter;
    internal SyncMonitor? Monitor { get; init; }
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

    public async Task<IReadOnlyDictionary<string, Fingerprint>> ScanAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(Root)) throw new DirectoryNotFoundException("The sync folder is unavailable. Restore its location before retrying.");
        SafeFileSystem.RejectReparsePoints(Root);
        var result = new SortedDictionary<string, Fingerprint>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = false };
        var directories = new Stack<string>();
        directories.Push(Root);
        while (directories.TryPop(out var directory))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException($"Unsupported link or placeholder: {path}");
                if ((attributes & FileAttributes.Directory) == 0 && Path.GetFileName(path).StartsWith(PathRules.TemporaryPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                var relative = Path.GetRelativePath(Root, path).Replace('\\', '/');
                if (filter?.Excludes(relative) == true) continue;
                PathRules.Validate(relative);
                if ((attributes & FileAttributes.Directory) != 0) directories.Push(path);
                else result.Add(relative, await Hashing.FileAsync(path, cancellationToken));
            }
        }
        return result;
    }

    internal string? BackupRoot { get; init; }
    public async Task<string?> BackupAsync(IEnumerable<string> paths, IReadOnlyDictionary<string, Fingerprint> expected, CancellationToken token)
    {
        string? backup = null;
        foreach (var path in paths)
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
        return backup;
    }

    public Task ApplyAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, CancellationToken cancellationToken) =>
        ApplySelectedAsync(desired, expected, content, null, cancellationToken);

    public async Task ApplySelectedAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, string? selected, CancellationToken cancellationToken)
    {
        desired.Validate();
        var staged = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            // Validate and stage every incoming file before removing or replacing any user content.
            foreach (var (relative, entry) in desired.Files)
            {
                if (selected is not null && relative != selected) continue;
                if (expected.GetValueOrDefault(relative) == entry.Fingerprint) continue;
                var temporary = Path.Combine(Root, PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
                staged.Add(relative, temporary);
                Monitor?.Report(new("Restoring download", relative, 0, entry.Length));
                await content.RestoreAsync(entry, temporary, cancellationToken);
            }
            var current = await ScanAsync(cancellationToken);
            if (current.Count != expected.Count || current.Any(pair => expected.GetValueOrDefault(pair.Key) != pair.Value))
                throw new IOException("Local files changed during synchronization. Retrying will preserve those edits.");

            foreach (var (relative, fingerprint) in expected)
            {
                if (selected is not null && relative != selected) continue;
                if (desired.Files.ContainsKey(relative)) continue;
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
        var destination = PathRules.Resolve(Root, relative);
        SafeFileSystem.RejectReparsePoints(destination);
        FileStream? held = null;
        try
        {
            if (expected is not null)
            {
                // Deny writes during the final compare/rename; permit atomic replacement on Windows.
                held = new(destination, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 128 * 1024, FileOptions.Asynchronous);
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
