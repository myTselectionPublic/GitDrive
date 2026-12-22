using GitDrive.Core;

namespace GitDrive.Application;

public interface ISyncRepository
{
    Task<Manifest> RefreshAsync(CancellationToken cancellationToken);
    // False means another device won the push race; refresh and plan again.
    Task<bool> PublishAsync(Manifest manifest, CancellationToken cancellationToken);
}

public sealed record HistoryCommit(string RemoteUrl, string Branch, string? ExpectedHead, string RootCommit, int PreviousCommits);
public sealed record HistoryResetPreview(Guid Id, string RemoteUrl, string Branch, int Files, int Conflicts, int PreviousCommits, string NewCommit);

public interface IRepositoryMaintenance
{
    Task<HistoryCommit> PrepareHistoryResetAsync(Manifest manifest, CancellationToken cancellationToken);
    Task ApplyHistoryResetAsync(HistoryCommit commit, CancellationToken cancellationToken);
}

public interface IContentStore
{
    Task<FileEntry> CaptureAsync(string sourcePath, Fingerprint expected, CancellationToken cancellationToken);
    Task RestoreAsync(FileEntry entry, string destination, CancellationToken cancellationToken);
}

public interface IWorkspace
{
    string ResolveSource(string relative) => PathRules.Resolve(Root, relative);
    string Root { get; }
    Task<IReadOnlyDictionary<string, Fingerprint>> ScanAsync(CancellationToken cancellationToken);
    Task ApplyAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, CancellationToken cancellationToken);
}

public interface ISyncState
{
    Task<Manifest> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(Manifest manifest, CancellationToken cancellationToken);
}

public sealed record SyncResult(int Files, int Conflicts, DateTimeOffset CompletedAt)
{
    public TimeSpan Duration { get; init; }
    public long LogicalBytes { get; init; }
    public PendingChange[] Changes { get; init; } = [];
}
public sealed record SyncStatus(string Message, bool IsError = false, SyncResult? Result = null, SafetyReview? Review = null, DateTimeOffset? RetryAt = null, bool Offline = false, string? Category = null, FileIssueException[]? Issues = null);
