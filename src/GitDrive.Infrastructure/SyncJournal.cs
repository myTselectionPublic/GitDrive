using GitDrive.Application;

namespace GitDrive.Infrastructure;

public sealed class SpaceException(string message) : IOException(message);

internal sealed class SyncJournal(string data, string folder, string file = "operation.json") : ISyncJournal
{
    private readonly string path = Path.Combine(data, file);
    internal Func<string, long> Available { get; init; } = root => new DriveInfo(root).AvailableFreeSpace;
    public bool Interrupted => File.Exists(path);
    private sealed record Step(int Version, Guid Operation, SyncPhase Phase, DateTimeOffset Time);
    private Guid operation;

    public Task BeginAsync(CancellationToken token)
    {
        operation = Guid.NewGuid();
        CheckSpace([]);
        return CheckpointAsync(SyncPhase.Refresh, token);
    }

    public Task CheckpointAsync(SyncPhase phase, CancellationToken token) =>
        JsonFiles.WriteAsync(path, new Step(1, operation, phase, DateTimeOffset.UtcNow), token);

    public void Complete()
    {
        SafeFileSystem.RejectReparsePoints(path);
        File.Delete(path);
    }

    public void CheckSpace(IReadOnlyList<PendingChange> plan)
    {
        var requests = new Dictionary<string, long>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        void Reserve(string location, long bytes)
        {
            var volume = Path.GetPathRoot(Path.GetFullPath(location))!;
            requests[volume] = checked(requests.GetValueOrDefault(volume, 16_000_000) + bytes);
        }
        // Allow for private capture, Git checkout and pack, download spools and final staging.
        var incoming = plan.Where(p => p.Action == "Download").Sum(p => p.Bytes);
        var outgoing = plan.Where(p => p.Action == "Upload").Sum(p => p.Bytes);
        Reserve(data, checked(3 * outgoing + 2 * incoming));
        Reserve(folder, incoming);
        foreach (var (volume, needed) in requests)
        {
            var available = Available(volume);
            if (available < needed)
                throw new SpaceException($"Low disk space on {volume} Free at least {Math.Ceiling((needed - available) / 1e6):N0} MB more before retrying.");
        }
    }
}
