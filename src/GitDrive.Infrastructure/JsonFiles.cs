using System.Text.Json;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public static class JsonFiles
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static async Task<T> ReadAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        SafeFileSystem.RejectReparsePoints(path);
        if (new FileInfo(path).Length > 128_000_000) throw new InvalidDataException("JSON document is too large.");
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<T>(stream, Options, cancellationToken) ?? throw new InvalidDataException("Empty JSON document.");
    }

    public static async Task WriteAsync<T>(string path, T value, CancellationToken cancellationToken = default)
    {
        SafeFileSystem.RejectReparsePoints(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, value, Options, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }
            await SafeFileSystem.RetrySharingViolationAsync(() => File.Move(temporary, path, overwrite: true), cancellationToken);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class JsonSyncState(string path, BackupFolder[]? sources = null) : ISyncState
{
    // Private baseline only. A retired virtual prefix must never imply a local deletion.
    private sealed record Snapshot(string Format, int Version, SortedDictionary<string, FileEntry> Files, string[]? BackupPrefixes);
    private readonly string[] prefixes = (sources ?? []).Select(s => s.Alias).ToArray();

    public async Task<Manifest> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return new();
        var snapshot = await JsonFiles.ReadAsync<Snapshot>(path, cancellationToken);
        var manifest = new Manifest { Format = snapshot.Format, Version = snapshot.Version, Files = snapshot.Files };
        manifest.Validate();
        var changed = prefixes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        changed.SymmetricExceptWith(snapshot.BackupPrefixes ?? []);
        if (changed.Count > 0)
            foreach (var name in manifest.Files.Keys.Where(name => changed.Contains(name.Split('/')[0])).ToArray())
                manifest.Files.Remove(name);
        return manifest;
    }
    public Task SaveAsync(Manifest manifest, CancellationToken cancellationToken) =>
        JsonFiles.WriteAsync(path, new Snapshot(manifest.Format, manifest.Version, manifest.Files, prefixes), cancellationToken);
}
