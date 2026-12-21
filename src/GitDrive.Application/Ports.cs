using GitDrive.Core;

namespace GitDrive.Application;

public interface ISyncRepository
{
    Task<Manifest> RefreshAsync(CancellationToken cancellationToken);
    // False means another device won the push race; refresh and plan again.
    Task<bool> PublishAsync(Manifest manifest, CancellationToken cancellationToken);
}

public interface IContentStore
{
    Task<FileEntry> CaptureAsync(string sourcePath, Fingerprint expected, CancellationToken cancellationToken);
    Task RestoreAsync(FileEntry entry, string destination, CancellationToken cancellationToken);
}

public interface IWorkspace
{
    string Root { get; }
    Task<IReadOnlyDictionary<string, Fingerprint>> ScanAsync(CancellationToken cancellationToken);
    Task ApplyAsync(Manifest desired, IReadOnlyDictionary<string, Fingerprint> expected, IContentStore content, CancellationToken cancellationToken);
}

public interface ISyncState
{
    Task<Manifest> LoadAsync(CancellationToken cancellationToken);
    Task SaveAsync(Manifest manifest, CancellationToken cancellationToken);
}

public sealed record SyncResult(int Files, int Conflicts, DateTimeOffset CompletedAt);
public sealed record SyncStatus(string Message, bool IsError = false, SyncResult? Result = null);
