using System.Security.Cryptography;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

internal sealed class SplittingWriteStream(string directory, long maximumPartSize) : Stream
{
    private FileStream? current;
    private IncrementalHash? hash;
    private long length;
    public List<PartInfo> Parts { get; } = [];

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            OpenPart();
            var count = (int)Math.Min(buffer.Length, maximumPartSize - length);
            current!.Write(buffer[..count]);
            hash!.AppendData(buffer[..count]);
            length += count;
            buffer = buffer[count..];
            if (length == maximumPartSize) ClosePart();
        }
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    public void Finish()
    {
        if (Parts.Count == 0 && current is null) OpenPart();
        ClosePart();
    }

    private void OpenPart()
    {
        if (current is not null) return;
        current = new(ObjectStore.PartPath(directory, Parts.Count), FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024);
        hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        length = 0;
    }

    private void ClosePart()
    {
        if (current is null) return;
        current.Flush(flushToDisk: true);
        current.Dispose();
        current = null;
        Parts.Add(new(length, Convert.ToHexStringLower(hash!.GetHashAndReset())));
        hash.Dispose();
        hash = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { current?.Dispose(); hash?.Dispose(); }
        base.Dispose(disposing);
    }
    public override void Flush() => current?.Flush();
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
