using GitDrive.Core;

namespace GitDrive.Application;

public enum SyncPhase { Refresh, Capture, Publish, Apply, Baseline }

public interface ISyncJournal
{
    bool Interrupted { get; }
    Task BeginAsync(CancellationToken token);
    Task CheckpointAsync(SyncPhase phase, CancellationToken token);
    void CheckSpace(IReadOnlyList<PendingChange> plan);
    void Complete();
}

public interface IIncrementalWorkspace
{
    void Invalidate(string? relative);
    Task<IReadOnlyDictionary<string, Fingerprint>> ScanForSyncAsync(Manifest baseline, Manifest remote, bool full, CancellationToken token);
}
