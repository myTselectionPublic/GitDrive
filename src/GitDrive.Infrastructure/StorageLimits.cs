using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed record StorageLimits(int ReserveMB = 16, int BudgetMB = 0, bool HistoryEnabled = true)
{
    internal long ReserveBytes => ReserveMB * 1_000_000L;
    public int Threshold(long bytes) => BudgetMB <= 0 ? 0 :
        new[] { 95, 90, 75 }.FirstOrDefault(t => bytes >= BudgetMB * 10_000L * t);

    private StorageLimits Validate() => ReserveMB < 16 || BudgetMB < 0
        ? throw new IOException("Set a reserve of at least 16 MB and a nonnegative branch budget.") : this;

    internal static StorageLimits Read(string data)
    {
        var path = Path.Combine(data, "storage-limits.json");
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path)) return new();
        if (new FileInfo(path).Length > 4096) throw new IOException("Invalid storage settings.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return (JsonSerializer.Deserialize<StorageLimits>(stream, JsonFiles.Options) ??
            throw new IOException("Missing storage settings.")).Validate();
    }
    internal Task SaveAsync(string data, CancellationToken token) =>
        JsonFiles.WriteAsync(Path.Combine(data, "storage-limits.json"), Validate(), token);
}

// Reservations are shared by all profiles in the process. Replanning replaces the caller's prior claim.
internal static class VolumeBudget
{
    private static readonly Dictionary<object, Dictionary<string, long>> Claims = new();
    internal static void Check(object? owner, Dictionary<string, long> requests, long reserve, Func<string, long> available)
    {
        lock (Claims)
        {
            foreach (var (volume, bytes) in requests)
            {
                var other = Claims.Where(c => c.Key != owner).Sum(c => c.Value.GetValueOrDefault(volume));
                var shortage = checked(bytes + reserve + other - available(volume));
                if (shortage > 0) throw new SpaceException($"Low disk space on {volume} Free at least {Math.Ceiling(shortage / 1e6):N0} MB more or wait for other transfers.");
            }
            if (owner != null) Claims[owner] = requests;
        }
    }

    internal static void Release(object owner) { lock (Claims) Claims.Remove(owner); }

    internal static void History(string data)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(data))!;
        Check(null, new() { [root] = 0 }, StorageLimits.Read(data).ReserveBytes, r => new DriveInfo(r).AvailableFreeSpace);
    }
}
