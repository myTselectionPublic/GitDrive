namespace GitDrive.Infrastructure;

public static class SafeFileSystem
{
    public static void RejectReparsePoints(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Symbolic links, junctions and cloud placeholders are not supported: {current}");
    }
}
