using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public enum ConflictChoice { Both, Local, Remote }

public sealed class ConflictLog(string directory) : IConflictLog
{
    private readonly string path = Path.Combine(directory, "conflicts.json");

    public async Task<List<FileConflict>> ReadAsync(CancellationToken token = default) =>
        File.Exists(path) ? await JsonFiles.ReadAsync<List<FileConflict>>(path, token) : [];

    public async Task RecordAsync(List<FileConflict> conflicts, CancellationToken token)
    {
        var list = await ReadAsync(token);
        await JsonFiles.WriteAsync(path, conflicts.Concat(list).Distinct().ToList(), token);
    }

    // Only called under the profile lease with its worker stopped. The next normal pass
    // publishes these as local edits, preserving concurrent remote edits via three-way merge.
    internal async Task<string?> ResolveAsync(LocalWorkspace workspace, FileConflict item, ConflictChoice choice, CancellationToken token)
    {
        var list = await ReadAsync(token);
        if (!list.Remove(item)) throw new IOException("This review is no longer pending.");
        string? backup = null;
        if (choice != ConflictChoice.Both)
        {
            PathRules.Validate(item.Path);
            var expected = await workspace.ScanAsync(token);
            var paths = new List<string> { item.Path };
            if (expected.GetValueOrDefault(item.Path) != (item.Remote ?? item.Local))
                throw new IOException("The original changed. Inspect the files and keep both to dismiss this review.");
            if (item.Copy is string copy)
            {
                PathRules.Validate(copy);
                if (item.Local is null || item.Remote is null || !copy.Contains(" (GitDrive conflict " + item.Local.Sha256[..12], StringComparison.Ordinal)
                    || expected.GetValueOrDefault(copy) != item.Local || copy.Equals(item.Path, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The conflict copy changed. Inspect the files before dismissing this review.");
                paths.Add(copy);
            }
            else if ((item.Local is null) == (item.Remote is null)) throw new InvalidDataException("Invalid conflict record.");
            backup = await workspace.BackupAsync(paths, expected, token);
            if (item.Copy is string duplicate)
            {
                if (choice == ConflictChoice.Local)
                {
                    var temp = Path.Combine(workspace.Root, PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
                    try
                    {
                        File.Copy(PathRules.Resolve(backup!, duplicate), temp);
                        if (await Hashing.FileAsync(temp, token) != item.Local) throw new IOException("Backup changed.");
                        await workspace.GuardedMutationAsync(item.Path, expected[item.Path], temp, token);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                await workspace.GuardedMutationAsync(duplicate, expected[duplicate], null, token);
            }
            else if ((choice == ConflictChoice.Local ? item.Local : item.Remote) is null)
                await workspace.GuardedMutationAsync(item.Path, expected[item.Path], null, token);
        }
        await JsonFiles.WriteAsync(path, list, token);
        return backup;
    }
}
