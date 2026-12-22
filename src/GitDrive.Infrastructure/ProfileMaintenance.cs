namespace GitDrive.Infrastructure;

public sealed record ReinitializeResult(string BackupDirectory, int ArchivedItems);

public static class ProfileMaintenance
{
    private static readonly string[] Items = ["repository", "repository.owner", "baseline.json", "staging", "hash-cache.json", "operation.json", "conflicts.json"];
    private sealed record Moves(Guid Id, string[] Names);

    // Caller holds the profile lease. Only roll back named moves, never replay a remote action.
    internal static void RecoverMoves(string data)
    {
        var marker = Path.Combine(data, "reinitialize.json");
        SafeFileSystem.RejectReparsePoints(marker);
        if (!File.Exists(marker)) return;
        var plan = System.Text.Json.JsonSerializer.Deserialize<Moves>(File.ReadAllText(marker), JsonFiles.Options);
        if (plan?.Names == null || plan.Id == Guid.Empty || plan.Names.Any(n => !Items.Contains(n)))
            throw new IOException("Invalid re-initialization record. Check maintenance-backups before resuming.");
        foreach (var name in plan.Names.Reverse())
        {
            var original = Path.Combine(data, name);
            var saved = Path.Combine(data, "maintenance-backups", plan.Id.ToString("N"), name);
            SafeFileSystem.RejectReparsePoints(original);
            SafeFileSystem.RejectReparsePoints(saved);
            if (Path.Exists(original) == Path.Exists(saved))
                throw new IOException("Cannot safely roll back re-initialization. Check maintenance-backups for missing or duplicate items.");
            if (Directory.Exists(saved)) Directory.Move(saved, original);
            else if (File.Exists(saved)) File.Move(saved, original);
        }
        File.Delete(marker);
    }

    public static async Task<ReinitializeResult> ReinitializeAsync(SyncProfile profile, string dataDirectory,
        CancellationToken cancellationToken = default, bool allowLocalRemoteForTests = false)
    {
        dataDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        (allowLocalRemoteForTests ? profile with { RemoteUrl = "https://example.invalid/test.git" } : profile).Validate(dataDirectory);
        if (!Directory.Exists(profile.Folder)) throw new DirectoryNotFoundException("Restore the local GitDrive folder before re-initializing.");
        SafeFileSystem.RejectReparsePoints(dataDirectory);
        Directory.CreateDirectory(dataDirectory);
        using var lease = new FileStream(Path.Combine(dataDirectory, "sync.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        ProfileIdentity.Bind(profile, dataDirectory);
        RecoverMoves(dataDirectory);
        if (ProfileDiagnostics.Pending(dataDirectory)) throw new IOException("Review the interruption in Diagnostics first.");
        var owner = Path.Combine(dataDirectory, "repository.owner");
        var repository = Path.Combine(dataDirectory, "repository");
        if (File.Exists(owner))
        {
            SafeFileSystem.RejectReparsePoints(owner);
            if (await File.ReadAllTextAsync(owner, cancellationToken) != $"gitdrive-cache-v1\n{profile.RemoteUrl}\n{profile.Branch}\n")
                throw new IOException("The private cache belongs to another repository. Use a separate profile.");
        }
        else if (Directory.Exists(repository) && Directory.EnumerateFileSystemEntries(repository).Any())
            throw new IOException("Refusing to move an unowned nonempty Git directory. Use a separate profile.");

        var backup = Path.Combine(dataDirectory, "maintenance-backups", Guid.NewGuid().ToString("N"));
        var moves = new List<(string Source, string Target, bool Directory)>();
        foreach (var name in Items)
        {
            var source = Path.Combine(dataDirectory, name);
            var target = Path.Combine(backup, name);
            EnsureContained(dataDirectory, source);
            EnsureContained(dataDirectory, target);
            SafeFileSystem.RejectReparsePoints(source);
            SafeFileSystem.RejectReparsePoints(target);
            if (Directory.Exists(source))
            {
                CheckTree(source, cancellationToken);
                moves.Add((source, target, true));
            }
            else if (File.Exists(source)) moves.Add((source, target, false));
        }
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(backup);
        var marker = Path.Combine(dataDirectory, "reinitialize.json");
        await JsonFiles.WriteAsync(marker, new Moves(Guid.Parse(Path.GetFileName(backup)), moves.Select(m => Path.GetFileName(m.Source)).ToArray()), cancellationToken);
        var completed = new List<(string Source, string Target, bool Directory)>();
        try
        {
            foreach (var move in moves)
            {
                if (move.Directory) await MoveDirectoryAsync(move.Source, move.Target);
                else File.Move(move.Source, move.Target);
                completed.Add(move);
            }
            File.Delete(marker);
        }
        catch (Exception exception)
        {
            try
            {
                foreach (var move in completed.AsEnumerable().Reverse())
                {
                    EnsureContained(dataDirectory, move.Source);
                    EnsureContained(dataDirectory, move.Target);
                    if (move.Directory) await MoveDirectoryAsync(move.Target, move.Source);
                    else File.Move(move.Target, move.Source);
                }
                File.Delete(marker);
            }
            catch (Exception rollback) { throw new IOException($"Re-initialization was interrupted. Recovery files are at {backup}. {rollback.Message}", exception); }
            throw new IOException("Could not rebuild local sync state. The original state was restored.", exception);
        }
        return new(backup, completed.Count);
    }

    // A Windows process may briefly hold the cache after Git exits. Retry only
    // uncompleted directory renames, including during rollback.
    private static async Task MoveDirectoryAsync(string source, string target)
    {
        for (var attempt = 0; ; attempt++)
        {
            SafeFileSystem.RejectReparsePoints(source);
            SafeFileSystem.RejectReparsePoints(target);
            try
            {
                Directory.Move(source, target);
                return;
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && attempt < 5 &&
                (error.HResult & 0xffff) is 5 or 32 or 33 && Directory.Exists(source) && !Path.Exists(target))
            {
                await Task.Delay(50 << attempt);
            }
        }
    }

    private static void EnsureContained(string root, string path)
    {
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Maintenance target escapes the private profile directory.");
    }

    private static void CheckTree(string root, CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                SafeFileSystem.RejectReparsePoints(path);
                if (Directory.Exists(path)) pending.Push(path);
            }
    }
}
