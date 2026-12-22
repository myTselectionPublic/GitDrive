using System.IO.Compression;

namespace GitDrive.Infrastructure;

public enum ScanMode { Automatic, Eco, Balanced, Maximum }
public enum ArchiveMode { Optimal, Fast, Maximum }

public sealed record PerformanceOptions(ScanMode Mode = ScanMode.Automatic, ArchiveMode Compression = ArchiveMode.Optimal,
    int VerifyMinutes = 0, bool StoreCompressed = true)
{
    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Compression) || VerifyMinutes is < 0 or > 1440)
            throw new ArgumentException("Choose a performance preset and a verification interval from 0 to 1440 minutes.");
    }

    public int Workers(bool conserve) => Mode switch
    {
        ScanMode.Eco => 1,
        ScanMode.Automatic when conserve => 1,
        ScanMode.Maximum => Math.Clamp(Environment.ProcessorCount, 1, 8),
        _ => Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
    };

    internal CompressionLevel Level(string path)
    {
        if (StoreCompressed && Path.GetExtension(path).ToLowerInvariant() is
            ".zip" or ".7z" or ".rar" or ".gz" or ".xz" or ".jpg" or ".jpeg" or ".png" or ".mp4" or ".mkv" or ".mp3" or ".webp")
            return CompressionLevel.NoCompression;
        return Compression switch
        {
            ArchiveMode.Fast => CompressionLevel.Fastest,
            ArchiveMode.Maximum => CompressionLevel.SmallestSize,
            _ => CompressionLevel.Optimal
        };
    }
}

public sealed record ScanReport(int Files, long Bytes, int Cached, int Workers, TimeSpan Duration, bool Full);
