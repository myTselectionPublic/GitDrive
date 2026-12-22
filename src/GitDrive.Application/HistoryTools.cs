using GitDrive.Core;

namespace GitDrive.Application;

public sealed record SnapshotChange(string Kind, string Path, long? Before, long? After, string? Original = null)
{
    public override string ToString() => $"{Kind,-10}  {(Original == null ? "" : Original + " → ")}{Path}    {Before?.ToString("N0") ?? "–"} → {After?.ToString("N0") ?? "–"} bytes";
}

public sealed partial class Recovery
{
    public async Task<IReadOnlyList<SnapshotChange>> CompareAsync(Revision before, Revision after, CancellationToken token)
    {
        Check(before);
        Check(after);
        var left = await repository.IndexAsync(before.Id, token);
        var right = await repository.IndexAsync(after.Id, token);
        var removed = left.Keys.Except(right.Keys).Where(p => !filter.Excludes(p)).ToHashSet();
        var added = right.Keys.Except(left.Keys).Where(p => !filter.Excludes(p)).ToArray();
        var matches = removed.GroupBy(p => left[p]).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        var result = new List<SnapshotChange>();
        foreach (var group in added.GroupBy(p => right[p]))
        {
            if (group.Count() == 1 && matches.TryGetValue(group.Key, out var old))
            {
                removed.Remove(old);
                result.Add(new("Renamed", group.Single(), group.Key.Length, group.Key.Length, old));
            }
            else foreach (var p in group) result.Add(new("Added", p, null, right[p].Length));
        }
        foreach (var p in removed) result.Add(new("Deleted", p, left[p].Length, null));
        foreach (var p in left.Keys.Intersect(right.Keys))
            if (!filter.Excludes(p) && left[p] != right[p]) result.Add(new("Modified", p, left[p].Length, right[p].Length));
        return result.OrderBy(x => x.Path, StringComparer.Ordinal).ToArray();
    }

    public async Task<IReadOnlyList<Revision>> SearchAsync(string query, string file, DateTime? from, DateTime? until, CancellationToken token)
    {
        var result = new List<Revision>();
        foreach (var r in revisions)
        {
            token.ThrowIfCancellationRequested();
            var day = r.Time.LocalDateTime.Date;
            if (day < from || day > until ||
                !(r.Subject + " " + r.Author + " " + r.Id).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            if (file.Length != 0 && !(await repository.IndexAsync(r.Id, token)).Keys.Any(p =>
                !filter.Excludes(p) && p.Contains(file, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(r);
        }
        return result;
    }

    public async Task ExportSnapshotAsync(Revision source, string folder, CancellationToken token)
    {
        Check(source);
        pending = null;
        if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException("Choose a separate empty directory.");
        var snapshot = filter.Included(await repository.LoadRevisionAsync(source.Id, null, token));
        snapshot.Validate();
        foreach (var (path, file) in snapshot.Files)
        {
            token.ThrowIfCancellationRequested();
            var target = PathRules.Resolve(folder, path);
            workspace.ValidateExport(target);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = Path.Combine(folder, PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
            try
            {
                await store.RestoreAsync(file, temp, token);
                workspace.ValidateExport(target);
                File.Move(temp, target, false);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
