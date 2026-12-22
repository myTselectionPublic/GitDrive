using GitDrive.Core;

namespace GitDrive.Application;

public sealed class SyncEngine(ISyncRepository repository, IContentStore content, IWorkspace workspace, ISyncState state, SyncFilter? exclusions = null, ISyncSafety? safety = null)
{
    private readonly SyncFilter filter = exclusions ?? new(new());
    private readonly SemaphoreSlim gate = new(1, 1);
    public Action? CheckAvailability { get; set; }
    public SyncPolicy Policy { get; init; } = new();
    public SyncMonitor Monitor { get; init; } = new();
    public ISyncJournal? MaintenanceJournal { get; init; }
    public ISyncJournal? Journal { get; init; }
    public void Invalidate(string? name = null) => (workspace as IIncrementalWorkspace)?.Invalidate(name);
    public IConflictLog? ConflictLog { get; init; }
    private PreparedReset? preparedReset;

    internal static void ValidateNames(IEnumerable<string> paths)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            var key = path.Normalize();
            if (!seen.TryAdd(key, path))
                throw new FileIssueException(path, $"Name collides with {seen[key]}", "Rename one copy before syncing");
        }
        foreach (var (key, path) in seen)
            for (int i = key.IndexOf('/'); i >= 0; i = key.IndexOf('/', i + 1))
                if (seen.ContainsKey(key[..i]))
                    throw new FileIssueException(path, "File blocks a folder", "Resolve the file and folder names before retrying");
    }

    public async Task<SyncResult> SyncAsync(CancellationToken cancellationToken = default, Guid? approval = null, bool incremental = false)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var recovering = Journal?.Interrupted == true;
            if (Journal is not null) await Journal.BeginAsync(cancellationToken);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                CheckAvailability?.Invoke();
                Monitor.Reset();
                Monitor.Incremental = incremental && !recovering && attempt == 0 && !approval.HasValue;
                Monitor.Report(new("Checking repository"));
                var remote = await repository.RefreshAsync(cancellationToken);
                // A missing/uninitialized remote has no deletion history. Upload current local
                // files rather than applying a stale baseline's files as remote deletions.
                var baseline = remote.IsUninitialized ? new Manifest() : await state.LoadAsync(cancellationToken);
                if (recovering && content is IInterruptedArchiveCheck audit)
                {
                    Monitor.Report(new("Verifying archives after interruption"));
                    foreach (var (name, entry) in remote.Files.Where(p => p.Value.Encoding == "gzip").DistinctBy(p => p.Value.Fingerprint))
                    {
                        try { await audit.VerifyArchiveAsync(entry, cancellationToken); }
                        catch (InvalidDataException ex) { throw new FileIssueException(name, "Archive verification failed", "Check Storage → Integrity before retrying", ex); }
                    }
                }
                Monitor.Report(new("Scanning local files"));
                baseline = filter.Included(baseline);
                var local = workspace is IIncrementalWorkspace cached
                    ? await cached.ScanForSyncAsync(baseline, remote, recovering || !incremental || attempt != 0 || approval.HasValue, cancellationToken)
                    : await workspace.ScanAsync(cancellationToken);
                if (Policy.ReceiveOnly && remote.IsUninitialized)
                    throw new IOException("No initialized source branch. Download cancelled.");
                var included = filter.Included(remote);
                var plan = Policy.Plan(baseline, local, included);
                ValidateNames(plan.Files.Keys);
                Monitor.Plan(plan, local, included, Policy.Mode);
                var deferred = (workspace as IDeferredScan)?.Deferred ?? [];
                if (deferred.Count > 0 && (Policy.Mode != SyncMode.TwoWay || Monitor.Pending.Any(c => c.Action != "Upload") ||
                    deferred.Any(d => !plan.Files.TryGetValue(d.Relative, out var item) || item.Fingerprint != local[d.Relative])))
                    throw deferred[0];
                Monitor.Report(new("Checking changes"));
                if (safety is not null) await safety.CheckAsync(baseline, local, remote, plan, approval, cancellationToken);
                approval = null;
                if (Journal is not null)
                {
                    Journal.ReserveSpace(Monitor.Pending);
                    await Journal.CheckpointAsync(SyncPhase.Capture, cancellationToken);
                }
                var desired = new Manifest { Version = remote.Version };
                var captured = new Dictionary<Fingerprint, FileEntry>();
                foreach (var existing in remote.Files.Values) captured.TryAdd(existing.Fingerprint, existing);
                foreach (var (path, file) in plan.Files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (file.RemoteEntry is not null) desired.Files[path] = file.RemoteEntry;
                    else
                    {
                        if (!captured.TryGetValue(file.Fingerprint, out var entry))
                        {
                            entry = await content.CaptureAsync(workspace.ResolveSource(file.SourcePath), file.Fingerprint, cancellationToken);
                            captured[file.Fingerprint] = entry;
                        }
                        desired.Files[path] = entry;
                    }
                }
                desired.Validate();
                if (Policy.Mode == SyncMode.MirrorToRemote && Monitor.Pending.Length > 0)
                {
                    var current = await workspace.ScanAsync(cancellationToken);
                    if (current.Count != local.Count || current.Any(pair => local.GetValueOrDefault(pair.Key) != pair.Value))
                        throw new IOException("Mirror source changed. Check the folder and retry.");
                }
                Monitor.Report(new(Policy.ReceiveOnly ? "Preparing downloads" : "Preparing Git snapshot"));
                if (Journal is not null) await Journal.CheckpointAsync(SyncPhase.Publish, cancellationToken);
                CheckAvailability?.Invoke();
                if (!Policy.ReceiveOnly && !await repository.PublishAsync(filter.PreserveExcluded(desired, remote), cancellationToken)) continue;
                // The baseline advances only after publication AND guarded materialization.
                // If interrupted, the previous baseline makes the next pass reconcile again.
                Monitor.Report(new(Policy.SendOnly ? "Finishing upload" : "Applying downloads"));
                if (Journal is not null) await Journal.CheckpointAsync(SyncPhase.Apply, cancellationToken);
                if (!Policy.SendOnly)
                {
                    if (Policy.ReceiveOnly)
                    {
                        var displaced = local.Keys.Where(path => desired.Files.TryGetValue(path, out var entry)
                            ? entry.Fingerprint != local[path] : Policy.Mode == SyncMode.MirrorToLocal);
                        await ((IRecoveryWorkspace)workspace).BackupAsync(displaced, local, cancellationToken);
                    }
                    CheckAvailability?.Invoke();
                    await workspace.ApplyAsync(desired, local, content, cancellationToken);
                }
                // Retained branch-only files were never synchronized to this device.
                if (Policy.Mode == SyncMode.Backup)
                    foreach (var path in desired.Files.Keys.Where(p => !local.ContainsKey(p)).ToArray()) desired.Files.Remove(path);
                if (ConflictLog is not null && plan.Reviews.Count > 0) await ConflictLog.RecordAsync(plan.Reviews, cancellationToken);
                if (Journal is not null) await Journal.CheckpointAsync(SyncPhase.Baseline, cancellationToken);
                CheckAvailability?.Invoke();
                await state.SaveAsync(desired, cancellationToken);
                if (safety is not null) await safety.CompletedAsync(cancellationToken);
                Journal?.Complete();
                if (deferred.Count > 0)
                {
                    Monitor.Reset();
                    throw new DeferredFilesException(deferred.ToArray());
                }
                var applied = Monitor.Pending;
                Monitor.Reset();
                return new(desired.Files.Count, plan.Conflicts, DateTimeOffset.Now)
                {
                    Duration = elapsed.Elapsed,
                    LogicalBytes = applied.Sum(c => c.Bytes),
                    Changes = applied.Take(1000).ToArray()
                };
            }
            throw new IOException("The remote changed repeatedly. Your files are safe; synchronization will retry.");
        }
        finally { Journal?.ReleaseSpace(); Monitor.Incremental = false; gate.Release(); }
    }

    public async Task<HistoryResetPreview> PrepareHistoryResetAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (Policy.Mode != SyncMode.TwoWay) throw new InvalidOperationException("History reset requires two-way sync.");
            preparedReset = null;
            var maintenance = repository as IRepositoryMaintenance ?? throw new NotSupportedException("This repository does not support history reset.");
            var remote = await repository.RefreshAsync(cancellationToken);
            var baseline = remote.IsUninitialized ? new Manifest() : await state.LoadAsync(cancellationToken);
            var local = await workspace.ScanAsync(cancellationToken);
            baseline = filter.Included(baseline);
            var plan = MergePlanner.Plan(baseline, local, filter.Included(remote));
            if (safety is not null) await safety.CheckAsync(baseline, local, remote, plan, null, cancellationToken);
            var desired = new Manifest();
            var captured = new Dictionary<Fingerprint, FileEntry>();
            foreach (var existing in remote.Files.Values) captured.TryAdd(existing.Fingerprint, existing);
            foreach (var (path, file) in plan.Files)
            {
                if (file.RemoteEntry is not null) desired.Files[path] = file.RemoteEntry;
                else
                {
                    if (!captured.TryGetValue(file.Fingerprint, out var entry))
                    {
                        entry = await content.CaptureAsync(workspace.ResolveSource(file.SourcePath), file.Fingerprint, cancellationToken);
                        captured[file.Fingerprint] = entry;
                    }
                    desired.Files[path] = entry;
                }
            }
            desired.Validate();
            var commit = await maintenance.PrepareHistoryResetAsync(filter.PreserveExcluded(desired, remote), cancellationToken);
            var preview = new HistoryResetPreview(Guid.NewGuid(), commit.RemoteUrl, commit.Branch, desired.Files.Count, plan.Conflicts, commit.PreviousCommits, commit.RootCommit);
            preparedReset = new(preview, commit, desired, local);
            return preview;
        }
        finally { gate.Release(); }
    }

    public async Task<SyncResult> ApplyHistoryResetAsync(Guid previewId, string confirmedBranch, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var prepared = preparedReset;
            if (prepared is null || prepared.Preview.Id != previewId) throw new InvalidOperationException("Prepare and review a new history reset first.");
            if (!string.Equals(confirmedBranch, prepared.Preview.Branch, StringComparison.Ordinal))
                throw new ArgumentException("Type the exact storage branch name to confirm removing its history.");
            if (Policy.Mode != SyncMode.TwoWay) throw new InvalidOperationException("History reset requires two-way sync.");
            preparedReset = null; // A confirmed attempt is one-shot, including a rejected lease.
            var current = await workspace.ScanAsync(cancellationToken);
            if (current.Count != prepared.Local.Count || current.Any(pair => prepared.Local.GetValueOrDefault(pair.Key) != pair.Value))
                throw new IOException("Local files changed during the preview. Review a new snapshot before removing history.");
            CheckAvailability?.Invoke();
            if (MaintenanceJournal != null)
            {
                await MaintenanceJournal.BeginAsync(cancellationToken);
                await MaintenanceJournal.CheckpointAsync(SyncPhase.Publish, cancellationToken);
            }
            await ((IRepositoryMaintenance)repository).ApplyHistoryResetAsync(prepared.Commit, cancellationToken);
            try
            {
                if (MaintenanceJournal != null) await MaintenanceJournal.CheckpointAsync(SyncPhase.Apply, cancellationToken);
                CheckAvailability?.Invoke();
                await workspace.ApplyAsync(prepared.Desired, prepared.Local, content, cancellationToken);
                if (MaintenanceJournal != null) await MaintenanceJournal.CheckpointAsync(SyncPhase.Baseline, cancellationToken);
                CheckAvailability?.Invoke();
                await state.SaveAsync(prepared.Desired, cancellationToken);
                MaintenanceJournal?.Complete();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            { throw new IOException("Branch history was reset, but local synchronization needs a retry. Your local edits are retained. " + exception.Message, exception); }
            return new(prepared.Desired.Files.Count, prepared.Preview.Conflicts, DateTimeOffset.Now);
        }
        finally { gate.Release(); }
    }

    private sealed record PreparedReset(HistoryResetPreview Preview, HistoryCommit Commit, Manifest Desired, IReadOnlyDictionary<string, Fingerprint> Local);
}
