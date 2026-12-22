using GitDrive.Application;

namespace GitDrive.Infrastructure;

// Persist typed events only. Provider output, file names and free text never enter the export.
public enum SyncEventKind { Started, Completed, Conflict, Review, Offline, Failed, Paused, Resolved, Recovery, LowSpace, Locked, Budget, Disconnected, Reconnected, Authentication, Update }
public sealed record ActivityEvent(DateTimeOffset Time, SyncEventKind Kind, int Files = 0, int Conflicts = 0, long Bytes = 0, double Seconds = 0)
{
    public override string ToString() => $"{Time.LocalDateTime:yyyy-MM-dd HH:mm:ss}    {Kind}" +
        (Kind is SyncEventKind.Completed or SyncEventKind.Conflict ? $"    {Files} files, {Conflicts} conflicts · {Bytes / 1e6:N2} MB · {Seconds:N1}s" : "");
}

public sealed class ActivityHistory(string directory)
{
    private readonly string path = Path.Combine(directory, "activity.json");
    private readonly List<ActivityEvent> entries = [];
    public IEnumerable<ActivityEvent> Entries => entries;

    public void Load()
    {
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path)) return;
        if (new FileInfo(path).Length > 1_000_000) throw new InvalidDataException("Activity history exceeds its size limit.");
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ActivityEvent[]>(File.ReadAllText(path), JsonFiles.Options);
        entries.Clear();
        entries.AddRange((loaded ?? []).Where(e => e is not null && Enum.IsDefined(e.Kind)).Take(1000));
    }

    public void Append(SyncEventKind kind, SyncResult? result = null)
    {
        entries.Insert(0, new(DateTimeOffset.UtcNow, kind, result?.Files ?? 0, result?.Conflicts ?? 0, result?.LogicalBytes ?? 0, result?.Duration.TotalSeconds ?? 0));
        if (entries.Count > 1000) entries.RemoveRange(1000, entries.Count - 1000);
        SafeFileSystem.RejectReparsePoints(path);
        Directory.CreateDirectory(directory);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, System.Text.Json.JsonSerializer.Serialize(entries, JsonFiles.Options));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public string[] Search(string query) => entries.Select(x => x.ToString())
        .Where(x => x.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
}
