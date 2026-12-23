using GitDrive.Application;
using GitDrive.Core;
using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed partial class GitRepository
{
    private readonly HashSet<string> history = new(StringComparer.Ordinal);
    public string? Head => remoteHead;

    public async Task<IReadOnlyList<Revision>> RevisionsAsync(CancellationToken token)
    {
        history.Clear();
        if (remoteHead is null) return [];
        if (BrowserData != null) return await CachedLogAsync(token);
        var log = await RunAsync(["log", "--first-parent", "-z", "--encoding=UTF-8", "--format=%H %ct %an%x1f%s", remoteHead, "--"], token);
        var revisions = new List<Revision>();
        foreach (var row in log.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            // Preserve spaces and empty subjects. Git separates records with NUL.
            var fields = row.Split(' ', 3);
            if (fields.Length != 3 || fields[0].Length is not (40 or 64) || !fields[0].All(Uri.IsHexDigit))
                throw new InvalidDataException("Invalid Git revision.");
            history.Add(fields[0]);
            var message = fields[2].Split('\u001f', 2);
            revisions.Add(new(fields[0], DateTimeOffset.FromUnixTimeSeconds(long.Parse(fields[1])), message[^1], message[0]));
        }
        return revisions;
    }

    private async Task<string> TreeAsync(string revision, CancellationToken token)
    {
        if (!history.Contains(revision)) throw new ArgumentException("Select a commit on this storage branch.");
        return (await RunAsync(["ls-tree", "-r", "-z", "-l", revision], token)).Output;
    }

    // Only read metadata while browsing. Raw blob IDs reflect edits even when manual commits leave stale manifests.
    public async Task<Dictionary<string, HistoricalFile>> IndexAsync(string revision, CancellationToken token)
    {
        if (!history.Contains(revision)) throw new IOException("Unknown revision.");
        if (Encryption != null)
        {
            var listing = await TreeAsync(revision,token);
            if (listing.Length == 0) return new();
            var map = await ReadMapAsync(revision,listing,token);
            return map.Snapshot.Files.ToDictionary(k=>k.Key,k=>new HistoricalFile(k.Value.Sha256,k.Value.Length));
        }
        if (BrowserData == null) return await ReadTreeIndexAsync(revision, token);
        var path = Path.Combine(IndexRoot, revision + ".json");
        if (await CachedAsync<Dictionary<string, HistoricalFile>>(path, token) is { } known &&
            known.Values.All(v => v?.Identity != null && v.Length >= 0))
        {
            foreach (var name in known.Keys) PathRules.Validate(name);
            return known;
        }
        VolumeBudget.History(BrowserData);
        var result = await ReadTreeIndexAsync(revision, token);
        VolumeBudget.History(BrowserData);
        await JsonFiles.WriteAsync(path, result, token);
        return result;
    }

    private async Task<Dictionary<string, HistoricalFile>> ReadTreeIndexAsync(string revision, CancellationToken token)
    {
        var tree = await TreeAsync(revision, token);
        var files = new Dictionary<string, HistoricalFile>(StringComparer.Ordinal);
        if (tree.Length == 0) return files;
        RepositoryLayout.ValidateTree(tree);
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = line.IndexOf('\t');
            var path = line[(tab + 1)..];
            var fields = line[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var length = long.Parse(fields[3]);
            paths.Add(path);
            if (path == RepositoryLayout.ReadableManifest && length > 128_000_000) throw new InvalidDataException("Historical manifest too large.");
            if (!path.StartsWith(".gitdrive/", StringComparison.Ordinal))
                files.Add(path, new(fields[2], length));
        }
        var json = await RunAsync(["show", revision + ":" + RepositoryLayout.ReadableManifest], token);
        var manifest = JsonSerializer.Deserialize<Manifest>(json.Output, JsonFiles.Options) ?? throw new InvalidDataException("Missing manifest.");
        manifest.Validate();
        foreach (var (name, entry) in manifest.Files)
        {
            if (entry.Encoding != "gzip" || files.ContainsKey(name)) continue;
            for (var n = 0; n < entry.Parts.Count; n++)
                if (!paths.Contains(RepositoryLayout.PartPath(entry, n))) throw new InvalidDataException($"Missing historical parts for {name}.");
            files.Add(name, new(entry.Sha256, entry.Length));
        }
        return files;
    }

    public async Task<Manifest> LoadRevisionAsync(string revision, string? selected, CancellationToken token)
    {
        var tree = await TreeAsync(revision, token);
        if (tree.Length == 0) return new();
        var snapshot = await CheckoutAsync(revision, tree, token);
        foreach (var (name, entry) in snapshot.Files)
        {
            if (selected is not null && selected != name) continue;
            await content.EnsureCachedAsync(entry, token);
            if (entry.Encoding != "gzip") continue;
            var verify = Path.Combine(Path.GetDirectoryName(root)!, "staging", "verify-" + Guid.NewGuid().ToString("N"));
            try { await content.RestoreAsync(entry, verify, token); }
            finally { if (File.Exists(verify)) File.Delete(verify); }
        }
        return snapshot;
    }

    public async Task PublishRestoreAsync(Manifest desired, string revision, CancellationToken token)
    {
        if (!history.Contains(revision) || remoteHead is null) throw new IOException("Reload the storage branch.");
        var observed = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], token);
        if ((await RunAsync(["rev-parse", "HEAD"], token)).Output.Trim() != remoteHead ||
            !observed.Output.StartsWith(remoteHead + "\t", StringComparison.Ordinal) ||
            !await PublishSnapshotAsync(desired, $"GitDrive: restore from {revision[..12]}", token))
            throw new IOException("The branch changed. Review recovery again.");
    }
}
