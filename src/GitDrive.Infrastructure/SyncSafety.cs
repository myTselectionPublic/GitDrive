using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed class SyncSafety(SafetyOptions options, string folder, string dataDirectory) : ISyncSafety
{
    internal SyncPolicy Policy { get; init; } = new();
    internal SyncMonitor? Monitor { get; init; }
    internal Func<string, string>? Resolve { get; init; }
    private sealed record Journal(bool Held, Dictionary<string, DateTimeOffset> Suspicious);
    private readonly string path = Path.Combine(dataDirectory, "safety-state.json");
    private Journal journal = new(false, new());
    private (Guid Id, string[] Entries)? pending;
    private static readonly HashSet<string> Compressed = new(StringComparer.OrdinalIgnoreCase)
        { ".zip", ".7z", ".rar", ".gz", ".jpg", ".jpeg", ".png", ".mp4", ".mp3", ".pdf", ".docx", ".xlsx", ".pptx" };

    public async Task CheckAsync(Manifest baseline, IReadOnlyDictionary<string, Fingerprint> local, Manifest remote,
        MergePlan plan, Guid? approval, CancellationToken token)
    {
        SafeFileSystem.RejectReparsePoints(path);
        journal = File.Exists(path) ? await JsonFiles.ReadAsync<Journal>(path, token) : new(false, new());
        var now = DateTimeOffset.UtcNow;
        var recent = journal.Suspicious.Where(p => p.Value >= now.AddMinutes(-options.WindowMinutes)).ToDictionary();
        var changes = new List<string>();
        var reasons = new List<string>();
        var deleted = 0;
        var extensions = 0;
        long bytes = 0;
        var added = plan.Files.Keys.Where(p => !baseline.Files.ContainsKey(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newStems = added.Select(p => Path.ChangeExtension(p, null)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, old) in baseline.Files)
        {
            token.ThrowIfCancellationRequested();
            if (!plan.Files.TryGetValue(name, out var updated))
            {
                // An unchanged file with different casing still exists in the resulting tree.
                if (added.TryGetValue(name, out var renamed) && plan.Files[renamed].Fingerprint == old.Fingerprint)
                    continue;
                deleted++;
                if (newStems.Contains(Path.ChangeExtension(name, null)) || newStems.Contains(name)) extensions++;
                changes.Add((local.ContainsKey(name) ? "Remove locally   " : "Delete from branch   ") + name);
            }
            else if (updated.Fingerprint != old.Fingerprint)
            {
                changes.Add("Replace   " + name);
                bytes += updated.Fingerprint.Length;
            }
            if (local.TryGetValue(name, out var current) && current != old.Fingerprint &&
                current.Length >= 1024 && !Compressed.Contains(Path.GetExtension(name)) &&
                await RandomLookingAsync(Resolve?.Invoke(name) ?? PathRules.Resolve(folder, name), token))
                recent[name] = now;
        }
        foreach (var name in added)
        {
            changes.Add("Add   " + name);
            bytes += plan.Files[name].Fingerprint.Length;
        }
        if (deleted > 0 && deleted == baseline.Files.Count) reasons.Add("All synced files would be removed.");
        else if (deleted * 100L > options.DeletePercent * (long)baseline.Files.Count)
            reasons.Add($"{deleted} of {baseline.Files.Count} synced files would be removed.");
        if (extensions >= options.SuspiciousCount) reasons.Add($"{extensions} file extensions changed.");
        if (recent.Count >= options.SuspiciousCount && changes.Count != 0)
            reasons.Add($"{recent.Count} files look unusually random within {options.WindowMinutes} minutes.");
        if (baseline.Files.Count > 0 && bytes >= options.VolumeMB * 1_000_000L)
            reasons.Add($"Changed data exceeds the {options.VolumeMB} MB review threshold.");
        if (Monitor is not null)
        {
            changes.Clear();
            var destructive = false;
            foreach (var change in Monitor.Pending)
            {
                var old = change.Action == "Upload" ? remote.Files.GetValueOrDefault(change.Path)?.Fingerprint
                    : local.GetValueOrDefault(change.Path);
                var replacing = old is not null && change.Action is "Upload" or "Download";
                changes.Add($"{change.Action}{(replacing ? " (replace)" : "")}   {change.Path}");
                if (Policy.Mode != SyncMode.TwoWay && (change.Action is "Remove locally" or "Delete on branch" ||
                    replacing && (Policy.Mode is SyncMode.MirrorToLocal or SyncMode.MirrorToRemote ||
                        old != baseline.Files.GetValueOrDefault(change.Path)?.Fingerprint))) destructive = true;
            }
            if (destructive) reasons.Add("Review destination deletions or replacements before continuing.");
            if (Policy.Preview && changes.Count > 0) reasons.Add("Preview requested for this sync.");
            if (Policy.Mode != SyncMode.TwoWay && changes.Count == 0) reasons.Clear();
        }
        if (journal.Held && changes.Count != 0 && reasons.Count == 0) reasons.Add("A previous safety pause still needs review.");
        if (reasons.Count == 0)
        {
            pending = null;
            journal = new(false, recent);
            return;
        }

        // Bind a single approval to all three scanned snapshots, including excluded remote data.
        var entries = baseline.Files.Select(p => $"B{p.Value.Sha256}:{p.Key}")
            .Concat(local.Select(p => $"L{p.Value.Sha256}:{p.Key}"))
            .Concat(remote.Files.Select(p => $"R{p.Value.Sha256}:{p.Key}")).ToArray();
        var previous = pending;
        pending = null;
        if (previous is { } reviewed && approval == reviewed.Id && entries.SequenceEqual(reviewed.Entries))
        {
            journal = new(false, new());
            return;
        }
        await JsonFiles.WriteAsync(path, new Journal(true, recent), token);
        var id = Guid.NewGuid();
        pending = (id, entries);
        throw new ReviewRequiredException(new(id, string.Join(" ", reasons), changes.ToArray()));
    }

    public async Task CompletedAsync(CancellationToken token)
    {
        if (journal.Suspicious.Count != 0 || File.Exists(path))
            await JsonFiles.WriteAsync(path, journal, token);
    }

    private static async Task<bool> RandomLookingAsync(string file, CancellationToken token)
    {
        SafeFileSystem.RejectReparsePoints(file);
        await using var stream = File.OpenRead(file);
        var sample = new byte[(int)Math.Min(stream.Length, 16384)];
        if (sample.Length < 1024) return false;
        await stream.ReadExactlyAsync(sample, token);
        var counts = new int[256];
        foreach (var b in sample) counts[b]++;
        return counts.Where(n => n > 0).Select(n => (double)n / sample.Length).Sum(p => -p * Math.Log2(p)) > 7.7;
    }
}
