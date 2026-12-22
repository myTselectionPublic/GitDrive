using System.Security.Cryptography;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public static class Hashing
{
    public static async Task<Fingerprint> FileAsync(string path, CancellationToken cancellationToken = default)
    {
        SafeFileSystem.RejectReparsePoints(path);
        FileStream? stream = null;
        await SafeFileSystem.RetrySharingViolationAsync(() =>
        {
            SafeFileSystem.RejectReparsePoints(path);
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
        }, cancellationToken);
        await using var input = stream!;
        return await StreamAsync(input, cancellationToken);
    }

    public static async Task<Fingerprint> StreamAsync(Stream stream, CancellationToken cancellationToken)
    {
        var length = stream.Length;
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        if (stream.Length != length) throw new IOException("A file changed during synchronization.");
        return new(Convert.ToHexStringLower(hash), length);
    }
}
