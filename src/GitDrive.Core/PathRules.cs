namespace GitDrive.Core;

public static class PathRules
{
    public const string TemporaryPrefix = ".gitdrive-tmp-";
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "CONIN$", "CONOUT$", "COM¹", "COM²", "COM³", "LPT¹", "LPT²", "LPT³" };

    public static void Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 30_000 || path.Contains('\\') || path.StartsWith('/'))
            throw new InvalidDataException("A file path must be relative and use forward slashes.");
        foreach (var segment in path.Split('/'))
        {
            if (segment.Length is 0 or > 240 || segment is "." or ".." || segment.EndsWith(' ') || segment.EndsWith('.') ||
                segment.Any(c => c < 32 || "<>:\"|?*".Contains(c)) || segment.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                segment.StartsWith(TemporaryPrefix, StringComparison.OrdinalIgnoreCase) || Reserved.Contains(segment.Split('.')[0]))
                throw new InvalidDataException($"Unsupported Windows file name: {segment}");
        }
    }

    public static string Resolve(string root, string relative)
    {
        Validate(relative);
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        var result = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Path escapes the sync folder.");
        return result;
    }

}
