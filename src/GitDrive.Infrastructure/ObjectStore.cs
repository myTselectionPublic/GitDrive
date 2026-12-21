using System.IO.Compression;
using System.Security.Cryptography;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed class ObjectStore : IContentStore
{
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
        var path = Path.Combine(root, "objects", sha256[..2], sha256);
        SafeFileSystem.RejectReparsePoints(path);
        return path;
    }

    public async Task<FileEntry> CaptureAsync(string sourcePath, Fingerprint expected, CancellationToken cancellationToken)
    {
        SafeFileSystem.RejectReparsePoints(sourcePath);
        var temporary = Path.Combine(staging, "capture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        try
        {
            await using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var compressed = expected.Length > StorageFormat.CompressionThreshold;
            using var parts = new SplittingWriteStream(temporary, compressed ? StorageFormat.PartSize : StorageFormat.CompressionThreshold);
            if (compressed)
            {
                await using var gzip = new GZipStream(parts, CompressionLevel.Optimal, leaveOpen: true);
                await input.CopyToAsync(gzip, cancellationToken);
            }
            else await input.CopyToAsync(parts, cancellationToken);
            parts.Finish();
            input.Position = 0;
            if (await Hashing.StreamAsync(input, cancellationToken) != expected)
                throw new IOException($"A file changed while being captured: {Path.GetFileName(sourcePath)}");
            var entry = new FileEntry(expected.Sha256, expected.Length, compressed ? "gzip" : "raw", parts.Parts);
            var destination = ObjectDirectory(expected.Sha256);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (!Directory.Exists(destination)) Directory.Move(temporary, destination);
            else
            {
                // Immutable content-addressed objects must agree; never silently reuse corrupted bytes.
                for (var i = 0; i < entry.Parts.Count; i++)
                {
                    var targetPart = PartPath(destination, i);
                    SafeFileSystem.RejectReparsePoints(targetPart);
                    if (!File.Exists(targetPart))
                    {
                        File.Move(PartPath(temporary, i), targetPart);
                        continue;
                    }
                    var existing = await Hashing.FileAsync(targetPart, cancellationToken);
                    if (existing != new Fingerprint(entry.Parts[i].Sha256, entry.Parts[i].Length))
                        throw new InvalidDataException("An existing repository object is corrupted.");
                }
            }
            return entry;
        }
        finally { DeleteTemporaryDirectory(temporary); }
    }

    public async Task RestoreAsync(FileEntry entry, string destination, CancellationToken cancellationToken)
    {
        var validation = new Manifest();
        validation.Files["restore"] = entry;
        validation.Validate();
        SafeFileSystem.RejectReparsePoints(destination);
        var joined = Path.Combine(staging, "restore-" + Guid.NewGuid().ToString("N"));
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
            using var originalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var decoded = entry.Encoding == "gzip" ? new GZipStream(stored, CompressionMode.Decompress, leaveOpen: true) : (Stream)stored;
            var buffer = new byte[128 * 1024];
            long total = 0;
            int read;
            while ((read = await decoded.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (read > entry.Length - total) throw new InvalidDataException("Decompressed content exceeds its declared size.");
                total += read;
                originalHash.AppendData(buffer.AsSpan(0, read));
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            if (total != entry.Length || Convert.ToHexStringLower(originalHash.GetHashAndReset()) != entry.Sha256)
                throw new InvalidDataException("Restored file failed integrity verification.");
            await output.FlushAsync(cancellationToken);
            output.Flush(flushToDisk: true);
        }
        finally { if (File.Exists(joined)) File.Delete(joined); }
    }

    private static void DeleteTemporaryDirectory(string path)
    {
        if (!Directory.Exists(path)) return;
        SafeFileSystem.RejectReparsePoints(path);
        foreach (var file in Directory.EnumerateFiles(path)) File.Delete(file);
        Directory.Delete(path); // Never follow or recursively delete an unexpected subdirectory.
    }
}
