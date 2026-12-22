using GitDrive.Core;

namespace GitDrive.Infrastructure;

// A metadata match is only a hint for an unchanged three-way entry. It can never
// supply a new upload fingerprint or authorize replacing or deleting a local file.
internal sealed class HashCache(string file)
{
    internal sealed record Stamp(long Modified, long Created, Fingerprint Hash);
    private Dictionary<string, Stamp> entries = new(StringComparer.Ordinal);
    private readonly object gate = new();
    private HashSet<string> changed = new(StringComparer.OrdinalIgnoreCase);
    private bool invalidateAll;
    private HashSet<string> dirty = [];
    private int hits;
    internal int Hits => hits;

    internal void Invalidate(string? relative)
    {
        lock (gate)
        {
            if (relative is null || changed.Count >= 10000) invalidateAll = true;
            else changed.Add(relative.Replace('\\', '/'));
        }
    }

    internal async Task BeginAsync(bool full, CancellationToken token)
    {
        hits = 0;
        lock (gate)
        {
            dirty = changed;
            changed = new(StringComparer.OrdinalIgnoreCase);
            full |= invalidateAll;
            invalidateAll = false;
        }
        if (full) { entries.Clear(); return; }
        if (entries.Count == 0 && File.Exists(file))
        {
            try { entries = await JsonFiles.ReadAsync<Dictionary<string, Stamp>>(file, token); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException) { entries.Clear(); }
        }
    }

    internal async Task<Stamp> ReadAsync(string path, string relative, Fingerprint? agreed, CancellationToken token)
    {
        var info = new FileInfo(path);
        var modified = info.LastWriteTimeUtc.Ticks;
        var created = info.CreationTimeUtc.Ticks;
        if (agreed is not null && !dirty.Contains(relative) && entries.TryGetValue(relative, out var saved) &&
            saved?.Hash == agreed && saved.Modified == modified && saved.Created == created && info.Length == agreed.Length)
        {
            Interlocked.Increment(ref hits);
            return saved;
        }
        var actual = await Hashing.FileAsync(path, token);
        info.Refresh();
        if (!info.Exists || info.Length != actual.Length || modified != info.LastWriteTimeUtc.Ticks || created != info.CreationTimeUtc.Ticks)
            throw new IOException("File changed during scan. GitDrive will retry.");
        return new(modified, created, actual);
    }

    internal async Task SaveAsync(Dictionary<string, Stamp> current, CancellationToken token)
    {
        entries = current;
        if (Hits == current.Count && current.Count > 0) return;
        try { await JsonFiles.WriteAsync(file, current, token); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Optional, never authoritative. */ }
    }
}
