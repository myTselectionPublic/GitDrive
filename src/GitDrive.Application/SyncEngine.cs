using GitDrive.Core;

namespace GitDrive.Application;

public sealed class SyncEngine(ISyncRepository repository, IContentStore content, IWorkspace workspace, ISyncState state)
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<SyncResult> SyncAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var baseline = await state.LoadAsync(cancellationToken);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var remote = await repository.RefreshAsync(cancellationToken);
                var local = await workspace.ScanAsync(cancellationToken);
                var plan = MergePlanner.Plan(baseline, local, remote);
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
                            entry = await content.CaptureAsync(PathRules.Resolve(workspace.Root, file.SourcePath), file.Fingerprint, cancellationToken);
                            captured[file.Fingerprint] = entry;
                        }
                        desired.Files[path] = entry;
                    }
                }
                desired.Validate();
                if (!await repository.PublishAsync(desired, cancellationToken)) continue;
                // The baseline advances only after publication AND guarded materialization.
                // If interrupted, the previous baseline makes the next pass reconcile again.
                await workspace.ApplyAsync(desired, local, content, cancellationToken);
                await state.SaveAsync(desired, cancellationToken);
                return new(desired.Files.Count, plan.Conflicts, DateTimeOffset.Now);
            }
            throw new IOException("The remote changed repeatedly. Your files are safe; synchronization will retry.");
        }
        finally { gate.Release(); }
    }
}
