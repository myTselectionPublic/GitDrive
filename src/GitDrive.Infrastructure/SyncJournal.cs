using GitDrive.Application;

namespace GitDrive.Infrastructure;

public sealed class SpaceException(string message) : IOException(message);

internal sealed class SyncJournal(string data, string folder, string file = "operation.json") : ISyncJournal
{
    private readonly string path = Path.Combine(data, file);
    internal Func<string, long> Available { get; init; } = root => new DriveInfo(root).AvailableFreeSpace;
    private readonly object reservation = new();
    public void ReleaseSpace() => VolumeBudget.Release(reservation);
    public void ReserveSpace(IReadOnlyList<PendingChange> plan) => Check(plan, reservation);
    public bool Interrupted => File.Exists(path);
    private sealed record Step(int Version, Guid Operation, SyncPhase Phase, DateTimeOffset Time);
    private Guid operation;

    public Task BeginAsync(CancellationToken token)
    {
        operation = Guid.NewGuid();
        CheckSpace([]);
        return CheckpointAsync(SyncPhase.Refresh, token);
    }

    internal Action<SyncPhase>? AfterCheckpoint { get; set; }
    public async Task CheckpointAsync(SyncPhase phase, CancellationToken token)
    {
        await JsonFiles.WriteAsync(path, new Step(1, operation, phase, DateTimeOffset.UtcNow), token);
        AfterCheckpoint?.Invoke(phase);
    }

    public void Complete()
    {
        SafeFileSystem.RejectReparsePoints(path);
        File.Delete(path);
    }

    public void CheckSpace(IReadOnlyList<PendingChange> plan) => Check(plan, null);
    private void Check(IReadOnlyList<PendingChange> plan, object? owner)
    {
        var reserve = StorageLimits.Read(data).ReserveBytes;
        var requests = new Dictionary<string, long>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        void Reserve(string location, long bytes)
        {
            var volume = Path.GetPathRoot(Path.GetFullPath(location))!;
            requests[volume] = checked(requests.GetValueOrDefault(volume) + bytes);
        }
        // Allow for private capture, Git checkout and pack, download spools and final staging.
        var incoming = plan.Where(p => p.Action == "Download").Sum(p => p.Bytes);
        var outgoing = plan.Where(p => p.Action == "Upload").Sum(p => p.Bytes);
        Reserve(data, checked(3 * outgoing + 2 * incoming));
        Reserve(folder, incoming);
        VolumeBudget.Check(owner, requests, reserve, Available);
    }
}
