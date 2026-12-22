namespace GitDrive.Infrastructure;

// Mark only disposable spools created under the exclusive profile lease.
// Never infer that a visible temporary file or retired cache contains no user data.
internal static class SpoolCleanup
{
    private const string Marker = ".gitdrive-spool-v1";
    private const string Owner = "GitDrive transient spool 1";

    internal static string Create(string root, string prefix)
    {
        var path = Path.Combine(root, prefix + Guid.NewGuid().ToString("N"));
        SafeFileSystem.RejectReparsePoints(path);
        if (Path.Exists(path)) throw new IOException("Spool already exists.");
        using var output = new StreamWriter(new FileStream(path + Marker, FileMode.CreateNew, FileAccess.Write, FileShare.None));
        output.Write(Owner);
        return path;
    }

    internal static void Forget(string path)
    {
        try
        {
            if (!Path.Exists(path)) File.Delete(path + Marker);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static void Sweep(string staging)
    {
        SafeFileSystem.RejectReparsePoints(staging);
        if (!Directory.Exists(staging)) return;
        foreach (var marker in Directory.EnumerateFiles(staging, "*" + Marker, SearchOption.TopDirectoryOnly))
        {
            try
            {
                var path = marker[..^Marker.Length];
                var name = Path.GetFileName(path);
                var dash = name.IndexOf('-');
                if (dash < 0 || !Guid.TryParseExact(name[(dash + 1)..], "N", out _)) continue;
                var kind = name[..dash];
                if (kind is not ("restore" or "cache" or "capture" or "audit")) continue;
                SafeFileSystem.RejectReparsePoints(marker);
                SafeFileSystem.RejectReparsePoints(path);
                if (new FileInfo(marker).Length != Owner.Length || File.ReadAllText(marker) != Owner) continue;
                if (kind is "restore" or "audit")
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                else if (Directory.Exists(path))
                {
                    var items = Directory.GetFileSystemEntries(path);
                    if (items.Any(item => (File.GetAttributes(item) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                        !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(item), @"\A(entry\.json|part-[0-9]{6}\.bin)\z"))) continue;
                    foreach (var item in items) File.Delete(item);
                    Directory.Delete(path);
                }
                Forget(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
