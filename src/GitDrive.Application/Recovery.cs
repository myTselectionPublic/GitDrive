using GitDrive.Core;

namespace GitDrive.Application;

public sealed record Revision(string Id, DateTimeOffset Time, string Subject = "", string Author = "");
public sealed record HistoricalFile(string Identity, long Length);
public sealed record FileVersion(Revision Source, string Path, long Length, DateTimeOffset? Deleted = null);
public sealed record RestorePreview(Guid Id, Revision Source, string? Path, string[] Changes, string? Backup);

public interface IHistoryRepository : ISyncRepository
{
    string? Head { get; }
    Task<IReadOnlyList<Revision>> RevisionsAsync(CancellationToken token);
    Task<Dictionary<string, HistoricalFile>> IndexAsync(string revision, CancellationToken token);
    Task<Manifest> LoadRevisionAsync(string revision, string? selected, CancellationToken token);
    Task PublishRestoreAsync(Manifest desired, string revision, CancellationToken token);
}

public interface IRecoveryWorkspace : IWorkspace
{
    void ValidateExport(string path);
    Task<string?> BackupAsync(IEnumerable<string> paths, IReadOnlyDictionary<string, Fingerprint> expected, CancellationToken token);
    Task ApplySelectedAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore store, IReadOnlySet<string>? paths, CancellationToken token);
}

// One maintenance session owns the private checkout. The normal worker is stopped for its lifetime.
public sealed partial class Recovery(IHistoryRepository repository, IContentStore store, IRecoveryWorkspace workspace, ISyncState state, SyncFilter filter)
{
    public ISyncJournal? Journal { get; init; }
    public Action? CheckAvailability { get; set; }
    public bool AllowRestore { get; init; } = true;
    private IReadOnlyList<Revision> revisions = [];
    private Prepared? pending;
    private sealed record Prepared(RestorePreview Preview, Manifest Desired, Manifest Baseline, IReadOnlyDictionary<string, Fingerprint> Local, HashSet<string>? Selection);

    public async Task<IReadOnlyList<Revision>> OpenAsync(CancellationToken token)
    {
        pending = null;
        await repository.RefreshAsync(token);
        revisions = await repository.RevisionsAsync(token);
        return revisions;
    }

    private void Check(Revision source)
    {
        if (!revisions.Contains(source)) throw new IOException("Choose a visible snapshot on this branch.");
    }

    public async Task<string[]> FilesAsync(Revision source, CancellationToken token)
    {
        Check(source);
        return (await repository.IndexAsync(source.Id, token)).Keys.Where(p => !filter.Excludes(p)).Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<List<FileVersion>> VersionsAsync(string path, CancellationToken token)
    {
        PathRules.Validate(path);
        if (filter.Excludes(path)) throw new IOException("This path is excluded from this profile.");
        var result = new List<FileVersion>();
        HistoricalFile? newer = null;
        foreach (var revision in revisions)
        {
            var current = (await repository.IndexAsync(revision.Id, token)).GetValueOrDefault(path);
            if (current is not null)
            {
                var version = new FileVersion(revision, path, current.Length);
                if (current == newer) result[^1] = version;
                else result.Add(version);
            }
            newer = current;
        }
        return result;
    }

    public async Task<List<FileVersion>> DeletedAsync(DateTimeOffset since, CancellationToken token)
    {
        var result = new List<FileVersion>();
        if (revisions.Count == 0) return result;
        var newer = await repository.IndexAsync(revisions[0].Id, token);
        var seen = newer.Keys.ToHashSet(StringComparer.Ordinal);
        for (var n = 1; n < revisions.Count && revisions[n - 1].Time >= since; n++)
        {
            var older = await repository.IndexAsync(revisions[n].Id, token);
            foreach (var (path, file) in older)
                if (!newer.ContainsKey(path) && !filter.Excludes(path) && seen.Add(path))
                    result.Add(new(revisions[n], path, file.Length, revisions[n - 1].Time));
            newer = older;
        }
        return result;
    }

    public async Task ExportAsync(Revision source, string path, string destination, CancellationToken token)
    {
        Check(source);
        pending = null;
        if (filter.Excludes(path)) throw new IOException("This file is excluded.");
        var snapshot = await repository.LoadRevisionAsync(source.Id, path, token);
        if (!snapshot.Files.TryGetValue(path, out var file)) throw new IOException("File unavailable.");
        workspace.ValidateExport(destination);
        var temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!, PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            await store.RestoreAsync(file, temp, token);
            File.Move(temp, destination, false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public Task<RestorePreview> PrepareAsync(Revision source, string? path, CancellationToken token) =>
        PrepareSelectionAsync(source, path == null ? null : [path], token);

    public async Task<RestorePreview> PrepareSelectionAsync(Revision source, string[]? paths, CancellationToken token)
    {
        if (!AllowRestore) throw new InvalidOperationException("Use Save copy or switch to two-way sync to restore in place.");
        pending = null;
        Check(source);
        var selection = paths?.ToHashSet(StringComparer.Ordinal);
        if (selection?.Count == 0) throw new IOException("Choose at least one file.");
        var path = selection?.Count == 1 ? selection.Single() : null;
        var snapshot = filter.Included(await repository.LoadRevisionAsync(source.Id, path, token));
        var remote = await repository.RefreshAsync(token);
        if (repository.Head != revisions[0].Id) throw new IOException("The branch changed. Reopen recovery.");
        var local = await workspace.ScanAsync(token);
        var desired = filter.Included(remote);
        Manifest next;
        if (selection != null)
        {
            next = filter.Included(await state.LoadAsync(token));
            foreach (var name in selection)
            {
                if (!snapshot.Files.TryGetValue(name, out var file)) throw new IOException("Select files in this snapshot.");
                desired.Files[name] = file;
                next.Files[name] = file;
            }
        }
        else next = desired = snapshot;
        next.Validate();
        var published = filter.PreserveExcluded(desired, remote);
        var changes = new List<string>();
        var backup = new List<string>();
        IEnumerable<string> names = selection is null
            ? local.Keys.Concat(desired.Files.Keys).Concat(remote.Files.Keys).Distinct().Where(p => !filter.Excludes(p)).Order(StringComparer.Ordinal)
            : selection.Order(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var before = local.GetValueOrDefault(name);
            var target = desired.Files.GetValueOrDefault(name)?.Fingerprint;
            var upstream = remote.Files.GetValueOrDefault(name)?.Fingerprint;
            if (before == target && upstream == target) continue;
            if (before is not null && before != target) backup.Add(name);
            changes.Add((target is null ? "Remove   " : "Restore   ") + name);
        }
        CheckAvailability?.Invoke();
        Journal?.CheckSpace(backup.Select(p => new PendingChange("Download", p, local[p].Length))
            .Concat(desired.Files.Where(p => (selection == null || selection.Contains(p.Key)) && local.GetValueOrDefault(p.Key) != p.Value.Fingerprint)
                .Select(p => new PendingChange("Download", p.Key, p.Value.Length))).ToArray());
        var backupDirectory = await workspace.BackupAsync(backup, local, token);
        var preview = new RestorePreview(Guid.NewGuid(), source, path ?? (selection == null ? null : $"{selection.Count} selected files"), changes.ToArray(), backupDirectory);
        pending = new(preview, published, next, local, selection);
        return preview;
    }

    public async Task ApplyAsync(Guid id, CancellationToken token)
    {
        var item = pending;
        pending = null;
        if (item is null || item.Preview.Id != id) throw new InvalidOperationException("Review a fresh recovery preview.");
        var current = await workspace.ScanAsync(token);
        if (current.Count != item.Local.Count || current.Any(pair => item.Local.GetValueOrDefault(pair.Key) != pair.Value))
            throw new IOException("Local files changed during the preview. Review again.");
        CheckAvailability?.Invoke();
        if (Journal != null)
        {
            await Journal.BeginAsync(token);
            await Journal.CheckpointAsync(SyncPhase.Publish, token);
        }
        await repository.PublishRestoreAsync(item.Desired, item.Preview.Source.Id, token);
        try
        {
            if (Journal != null) await Journal.CheckpointAsync(SyncPhase.Apply, token);
            CheckAvailability?.Invoke();
            await workspace.ApplySelectedAsync(filter.Included(item.Desired), current, store, item.Selection, token);
            if (Journal != null) await Journal.CheckpointAsync(SyncPhase.Baseline, token);
            CheckAvailability?.Invoke();
            await state.SaveAsync(item.Baseline, token);
            Journal?.Complete();
        }
        catch (Exception ex)
        {
            throw new IOException("The branch was restored but local recovery did not finish. Check local files and backups before resuming. " + ex.Message, ex);
        }
    }
}
