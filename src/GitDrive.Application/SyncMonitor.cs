using GitDrive.Core;

namespace GitDrive.Application;

public sealed record Transfer(string Stage, string? File = null, long Done = 0, long Total = 0,
    double Rate = 0, string? NetworkRate = null, double? SecondsLeft = null);

public sealed record PendingChange(string Action, string Path, long Bytes)
{
    public override string ToString() => $"{Action}    {Path}    {Bytes:N0} bytes";
}

public interface IConflictLog
{
    Task RecordAsync(List<FileConflict> conflicts, CancellationToken token);
}

// One snapshot per profile. Polling bounds the UI work even for fast streams.
public sealed class SyncMonitor
{
    private volatile Transfer transfer = new("");
    private volatile PendingChange[] changes = [];
    public bool Incremental { get; internal set; }
    public Transfer Current => transfer;
    public PendingChange[] Pending => changes;
    public void Report(Transfer value) => transfer = value;
    public void Reset() { transfer = new(""); changes = []; }

    public void Plan(MergePlan plan, IReadOnlyDictionary<string, Fingerprint> local, Manifest remote, SyncMode mode = SyncMode.TwoWay)
    {
        var list = new List<PendingChange>();
        foreach (var (path, file) in plan.Files)
        {
            if (file.Fingerprint != remote.Files.GetValueOrDefault(path)?.Fingerprint)
                list.Add(new("Upload", path, file.Fingerprint.Length));
            if (mode is not (SyncMode.Backup or SyncMode.MirrorToRemote) && file.Fingerprint != local.GetValueOrDefault(path))
                list.Add(new("Download", path, file.Fingerprint.Length));
        }
        if (mode != SyncMode.Download)
            foreach (var path in local.Keys.Except(plan.Files.Keys)) list.Add(new("Remove locally", path, 0));
        foreach (var path in remote.Files.Keys.Except(plan.Files.Keys)) list.Add(new("Delete on branch", path, 0));
        changes = list.ToArray();
    }
}
