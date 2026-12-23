using System.IO.Compression;
using System.Security.Cryptography;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed partial class ObjectStore : IContentStore, IInterruptedArchiveCheck
{
    public PerformanceOptions Performance { get; init; } = new();
    private long reused;
    internal long Reused => Interlocked.Read(ref reused);
    internal SyncMonitor? Monitor { get; init; }

    private async Task EncodeAsync(Stream input, Stream output, CancellationToken token)
    {
        if (Monitor is null) { await input.CopyToAsync(output, token); return; }
        var started = System.Diagnostics.Stopwatch.StartNew();
        var name = Path.GetFileName(((FileStream)input).Name);
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer, token)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            Monitor.Report(new("Preparing upload", name, input.Position, input.Length,
                input.Position / Math.Max(.001, started.Elapsed.TotalSeconds)));
        }
    }

    private readonly string root;
    private readonly string staging;

    public ObjectStore(string repositoryRoot, string stagingRoot)
    {
        root = Path.GetFullPath(repositoryRoot);
        staging = Path.GetFullPath(stagingRoot);
        SafeFileSystem.RejectReparsePoints(root);
        SafeFileSystem.RejectReparsePoints(staging);
        Directory.CreateDirectory(staging);
    }

    public static string PartPath(string directory, int index) => Path.Combine(directory, $"part-{index:D6}.bin");
    public string ObjectDirectory(string sha256)
    {
        if (!Manifest.IsHash(sha256)) throw new InvalidDataException("Invalid object identifier.");
        var path = Path.Combine(staging, "objects", sha256[..2], sha256);
        SafeFileSystem.RejectReparsePoints(path);
        return path;
    }

    public async Task<FileEntry> CaptureAsync(string sourcePath, Fingerprint expected, CancellationToken cancellationToken)
    {
        SafeFileSystem.RejectReparsePoints(sourcePath);
        var temporary = SpoolCleanup.Create(staging, "capture-");
        Directory.CreateDirectory(temporary);
        try
        {
            await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var compressed = expected.Length > StorageFormat.CompressionThreshold;
            using var parts = new SplittingWriteStream(temporary, compressed ? StorageFormat.PartSize : StorageFormat.CompressionThreshold);
            if (compressed)
            {
                await using var gzip = new GZipStream(parts, Performance.Level(sourcePath), leaveOpen: true);
                await EncodeAsync(input, gzip, cancellationToken);
            }
            else await EncodeAsync(input, parts, cancellationToken);
            parts.Finish();
            input.Position = 0;
            if (await Hashing.StreamAsync(input, cancellationToken) != expected)
                throw new IOException($"A file changed while being captured: {Path.GetFileName(sourcePath)}");
            var entry = new FileEntry(expected.Sha256, expected.Length, compressed ? "gzip" : "raw", parts.Parts);
            await InstallCacheAsync(temporary, entry, cancellationToken);
            return entry;
        }
        finally { await CleanupAsync(temporary); SpoolCleanup.Forget(temporary); }
    }

    public async Task RestoreAsync(FileEntry entry, string destination, CancellationToken cancellationToken)
    {
        var validation = new Manifest();
        validation.Files["restore"] = entry;
        validation.Validate();
        await EnsureCachedAsync(entry, cancellationToken);
        SafeFileSystem.RejectReparsePoints(destination);
        var joined = SpoolCleanup.Create(staging, "restore-");
        try
        {
            await using (var combined = new FileStream(joined, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                for (var i = 0; i < entry.Parts.Count; i++)
                {
                    var path = PartPath(ObjectDirectory(entry.Sha256), i);
                    SafeFileSystem.RejectReparsePoints(path);
                    await using var part = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous);
                    var actual = await Hashing.StreamAsync(part, cancellationToken);
                    if (actual != new Fingerprint(entry.Parts[i].Sha256, entry.Parts[i].Length))
                        throw new InvalidDataException("An archive part is missing or corrupted. Local files were not replaced.");
                    part.Position = 0;
                    await part.CopyToAsync(combined, cancellationToken);
                }
            }
            await using var stored = File.OpenRead(joined);
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
            await DecodeAsync(entry, stored, output, cancellationToken);
            await output.FlushAsync(cancellationToken);
            output.Flush(flushToDisk: true);
        }
        finally { if (File.Exists(joined)) File.Delete(joined); SpoolCleanup.Forget(joined); }
    }

    // Always use the checked-out fragments. A healthy staging cache must never mask damaged repository data.
    public async Task VerifyArchiveAsync(FileEntry entry, CancellationToken token)
    {
        var path = Path.Combine(staging, "audit-" + Guid.NewGuid().ToString("N"));
        SafeFileSystem.RejectReparsePoints(path);
        await using var spool = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            128 * 1024, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        for (var i = 0; i < entry.Parts.Count; i++)
        {
            var source = PathRules.Resolve(root, RepositoryLayout.PartPath(entry, i));
            SafeFileSystem.RejectReparsePoints(source);
            await using var part = File.OpenRead(source);
            if (await Hashing.StreamAsync(part, token) != new Fingerprint(entry.Parts[i].Sha256, entry.Parts[i].Length))
                throw new InvalidDataException($"Archive part {i + 1} failed verification.");
            part.Position = 0;
            await part.CopyToAsync(spool, token);
        }
        spool.Position = 0;
        await DecodeAsync(entry, spool, Stream.Null, token);
    }

    private async Task DecodeAsync(FileEntry entry, Stream stored, Stream output, CancellationToken cancellationToken)
    {
        using var originalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var decoded = entry.Encoding == "gzip" ? new GZipStream(stored, CompressionMode.Decompress, leaveOpen: true) : (Stream)stored;
        var buffer = new byte[128 * 1024];
        var started = System.Diagnostics.Stopwatch.StartNew();
        var name = Monitor?.Current.File;
        long total = 0;
        int read;
        while ((read = await decoded.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (read > entry.Length - total) throw new InvalidDataException("Decompressed content exceeds its declared size.");
            total += read;
            if (name is not null) Monitor?.Report(new("Restoring download", name, total, entry.Length,
                total / Math.Max(.001, started.Elapsed.TotalSeconds)));
            originalHash.AppendData(buffer.AsSpan(0, read));
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (total != entry.Length || Convert.ToHexStringLower(originalHash.GetHashAndReset()) != entry.Sha256)
            throw new InvalidDataException("Restored file failed integrity verification.");
    }

    public async Task EnsureCachedAsync(FileEntry entry, CancellationToken cancellationToken)
    {
        var directory = ObjectDirectory(entry.Sha256);
        var metadata = Path.Combine(directory, "entry.json");
        if (File.Exists(metadata))
        {
            var cached = await JsonFiles.ReadAsync<FileEntry>(metadata, cancellationToken);
            // Original length is still enforced during decode; reuse matching stored bytes.
            if (cached.Sha256 == entry.Sha256 && cached.Encoding == entry.Encoding && cached.Parts.SequenceEqual(entry.Parts)) return;
        }
        var relative = entry.RepositoryPath;
        if (entry.Encoding == "raw" && relative is null)
        {
            var manifest = await JsonFiles.ReadAsync<Manifest>(Path.Combine(root, RepositoryLayout.ReadableManifest), cancellationToken);
            relative = manifest.Files.FirstOrDefault(pair => pair.Value.Fingerprint == entry.Fingerprint && pair.Value.Encoding == "raw").Key
                ?? throw new InvalidDataException("Cannot locate a readable file in the repository.");
        }
        var temporary = SpoolCleanup.Create(staging, "cache-");
        Directory.CreateDirectory(temporary);
        try
        {
            for (var i = 0; i < entry.Parts.Count; i++)
            {
                var source = PathRules.Resolve(root, entry.Encoding == "raw" ? relative! : RepositoryLayout.PartPath(entry, i));
                await CopyVerifiedAsync(source, PartPath(temporary, i), entry.Parts[i], cancellationToken);
            }
            await InstallCacheAsync(temporary, entry, cancellationToken);
        }
        finally { await CleanupAsync(temporary); SpoolCleanup.Forget(temporary); }
    }

    public Task CopyToRepositoryAsync(string relative, FileEntry entry, CancellationToken cancellationToken) =>
        CopyToRepositoryAsync(relative, entry, cancellationToken, frozen: false);

    internal async Task CopyToRepositoryAsync(string relative, FileEntry entry, CancellationToken cancellationToken, bool frozen)
    {
        if (!frozen) await EnsureCachedAsync(entry, cancellationToken);
        for (var i = 0; i < entry.Parts.Count; i++)
        {
            var target = entry.Encoding == "raw" ? relative : RepositoryLayout.PartPath(entry, i);
            var destination = PathRules.Resolve(root, target);
            SafeFileSystem.RejectReparsePoints(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (File.Exists(destination) && new FileInfo(destination).Length == entry.Parts[i].Length &&
                await Hashing.FileAsync(destination, cancellationToken) == new Fingerprint(entry.Parts[i].Sha256, entry.Parts[i].Length))
            {
                Interlocked.Increment(ref reused);
                continue;
            }
            if (File.Exists(destination)) File.Delete(destination); // Owned cache only; all sources were cached first.
            await CopyVerifiedAsync(PartPath(ObjectDirectory(entry.Sha256), i), destination, entry.Parts[i], cancellationToken);
        }
    }

    private async Task InstallCacheAsync(string temporary, FileEntry entry, CancellationToken cancellationToken)
    {
        await JsonFiles.WriteAsync(Path.Combine(temporary, "entry.json"), entry, cancellationToken);
        var destination = ObjectDirectory(entry.Sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        cancellationToken.ThrowIfCancellationRequested();
        // Keep the entire old object intact until the verified replacement is in place.
        // Removing individual parts first can leave stale metadata pointing at missing data.
        var previous = Directory.Exists(destination) ? Path.Combine(staging, "retired-" + Guid.NewGuid().ToString("N")) : null;
        if (previous is not null) await MoveAsync(destination, previous, cancellationToken);
        try { await MoveAsync(temporary, destination, cancellationToken); }
        catch
        {
            if (previous is not null && !Path.Exists(destination))
                await MoveAsync(previous, destination, CancellationToken.None);
            throw;
        }
        if (previous is not null) await CleanupAsync(previous);
    }

    private static async Task CopyVerifiedAsync(string source, string destination, PartInfo expected, CancellationToken cancellationToken)
    {
        SafeFileSystem.RejectReparsePoints(source);
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous);
        if (input.Length != expected.Length) throw new InvalidDataException("Repository content has an incorrect stored size.");
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer.AsSpan(0, read));
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != expected.Sha256)
            throw new InvalidDataException("Repository content failed integrity verification.");
    }

    private static Task MoveAsync(string source, string target, CancellationToken token) =>
        SafeFileSystem.RetrySharingViolationAsync(() =>
        {
            SafeFileSystem.RejectReparsePoints(source);
            SafeFileSystem.RejectReparsePoints(target);
            Directory.Move(source, target);
        }, token);

    private static async Task CleanupAsync(string path)
    {
        // Only discarded, unique staging paths reach this method. A scanner can keep
        // one locked past cancellation. Never replace the original result with that error.
        try { await SafeFileSystem.RetrySharingViolationAsync(() => DeleteTemporaryDirectory(path), CancellationToken.None); }
        catch (Exception ex) when (SafeFileSystem.SharingError(ex)) { }
    }

    private static void DeleteTemporaryDirectory(string path)
    {
        if (!Directory.Exists(path)) return;
        SafeFileSystem.RejectReparsePoints(path);
        foreach (var file in Directory.EnumerateFiles(path)) File.Delete(file);
        Directory.Delete(path); // Never follow or recursively delete an unexpected subdirectory.
    }
}
