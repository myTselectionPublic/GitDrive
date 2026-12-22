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
    void ReleaseSpace() { }
    void ReserveSpace(IReadOnlyList<PendingChange> plan) => CheckSpace(plan);
}

public interface IInterruptedArchiveCheck
{
    Task VerifyArchiveAsync(FileEntry entry, CancellationToken token);
}

public sealed class FileIssueException(string relative, string reason, string advice, Exception? inner = null)
    : IOException($"{relative} · {reason}. {advice}", inner)
{
    public string Relative => relative;
    public string Reason => reason;
    public string Advice => advice;
}

public sealed class DeferredFilesException(FileIssueException[] issues)
    : IOException($"{issues.Length} busy file(s) deferred. Other uploads completed. See Options → Sync issues.")
{
    public FileIssueException[] Issues => issues;
}

public interface IDeferredScan
{
    IReadOnlyList<FileIssueException> Deferred { get; }
}

public interface IIncrementalWorkspace
{
    void Invalidate(string? relative);
    Task<IReadOnlyDictionary<string, Fingerprint>> ScanForSyncAsync(Manifest baseline, Manifest remote, bool full, CancellationToken token);
}
