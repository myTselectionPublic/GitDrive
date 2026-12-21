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
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class JsonSyncState(string path) : ISyncState
{
    public async Task<Manifest> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return new();
        var manifest = await JsonFiles.ReadAsync<Manifest>(path, cancellationToken);
        manifest.Validate();
        return manifest;
    }
    public Task SaveAsync(Manifest manifest, CancellationToken cancellationToken) => JsonFiles.WriteAsync(path, manifest, cancellationToken);
}
