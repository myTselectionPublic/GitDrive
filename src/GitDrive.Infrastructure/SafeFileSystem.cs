namespace GitDrive.Infrastructure;

public static class SafeFileSystem
{
    internal static bool SharingError(Exception error) => OperatingSystem.IsWindows() &&
        error is IOException or UnauthorizedAccessException && (error.HResult & 0xffff) is 5 or 32 or 33;

    internal static async Task RetrySharingViolationAsync(Action action, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try { action(); return; }
            catch (Exception ex) when (attempt < 5 && SharingError(ex))
            {
                await Task.Delay(50 << attempt, token);
            }
        }
    }

    public static void RejectReparsePoints(string path)
    {
        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Symbolic links, junctions and cloud placeholders are not supported: {current}");
    }
}
