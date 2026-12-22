using GitDrive.Core;
using System.IO.Enumeration;

namespace GitDrive.Application;

public sealed record SafetyOptions(int DeletePercent = 20, int SuspiciousCount = 25, int WindowMinutes = 10,
    int VolumeMB = 1000, string Exclusions = "")
{
    public string[] Patterns()
    {
        if (DeletePercent is < 1 or > 100 || SuspiciousCount is < 1 or > 10000 ||
            WindowMinutes is < 1 or > 1440 || VolumeMB is < 1 or > 1000000)
            throw new ArgumentException("Check the safety thresholds shown in settings.");
        var patterns = Exclusions.Replace('\\', '/').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.TrimEnd('/')).ToArray();
        if (patterns.Length > 100 || patterns.Any(p => p.Length is 0 or > 256 || p.StartsWith('/') || p.Contains(':') || p.Split('/').Any(s => s is "." or ".." or "")))
            throw new ArgumentException("Use up to 100 relative exclusions, one per line. Use * and ? as wildcards.");
        return patterns;
    }
}

public sealed class SyncFilter(SafetyOptions options, SyncPolicy? policy = null)
{
    private readonly string[] patterns = options.Patterns();
    private readonly string[] includes = new SafetyOptions(Exclusions: policy?.Includes ?? "").Patterns();
    private readonly string[] folders = policy?.SelectedFolders() ?? [];
    private static bool Below(string path, string folder) => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);
    public bool SkipDirectory(string path) => Matches(patterns, path) ||
        folders.Length != 0 && !folders.Any(f => f.Equals(path, StringComparison.OrdinalIgnoreCase) || Below(path, f) || Below(f, path));
    public bool Excludes(string path) => Matches(patterns, path) ||
        folders.Length != 0 && !folders.Any(f => Below(path, f)) ||
        includes.Length != 0 && !Matches(includes, path);

    private static bool Matches(string[] patterns, string path)
    {
        if (patterns.Length == 0) return false;
        var start = 0;
        while (true)
        {
            var end = path.IndexOf('/', start);
            if (end < 0) end = path.Length;
            foreach (var pattern in patterns)
                if (FileSystemName.MatchesSimpleExpression(pattern, pattern.Contains('/') ? path.AsSpan(0, end) : path.AsSpan(start, end - start), true))
                    return true;
            if (end == path.Length) return false;
            start = end + 1;
        }
    }

    public Manifest Included(Manifest source)
    {
        var result = new Manifest();
        foreach (var (path, entry) in source.Files)
            if (!Excludes(path)) result.Files.Add(path, entry);
        return result;
    }

    public Manifest PreserveExcluded(Manifest included, Manifest current)
    {
        var result = new Manifest();
        foreach (var (path, entry) in included.Files)
        {
            if (Excludes(path)) throw new IOException($"An exclusion blocks a conflict copy: {path}");
            result.Files.Add(path, entry);
        }
        foreach (var (path, entry) in current.Files)
            if (Excludes(path)) result.Files.Add(path, entry);
        result.Validate();
        return result;
    }
}

public sealed record SafetyReview(Guid Id, string Reason, string[] Changes);
public sealed class ReviewRequiredException(SafetyReview review) : IOException(review.Reason)
{
    public SafetyReview Review { get; } = review;
}

public interface ISyncSafety
{
    Task CheckAsync(Manifest baseline, IReadOnlyDictionary<string, Fingerprint> local, Manifest remote,
        MergePlan plan, Guid? approval, CancellationToken token);
    Task CompletedAsync(CancellationToken token);
}
