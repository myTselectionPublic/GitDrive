using GitDrive.Application;
using GitDrive.Core;
using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed record UsageLine(string Label, long Bytes);
public sealed record StorageSample(DateTimeOffset Date, long Bytes);
public sealed record CapacityReport(UsageLine[] Categories, UsageLine[] Largest, StorageSample[] Growth,
    long Total, long Free, long Outgoing, long Needed, long Branch, int BudgetLevel);
public sealed record RepositoryStats(int Commits, DateTimeOffset First, string[] Activity, string[] Objects);

public sealed partial class StorageInspector
{
    internal SyncProfile Profile { get; init; } = null!;
    public StorageLimits Limits => StorageLimits.Read(directory);
    public Task ConfigureAsync(StorageLimits settings, CancellationToken token) => settings.SaveAsync(directory, token);
    public string PendingOperations => string.Join(", ", new[] { "operation", "restore", "reset", "reinitialize" }
        .Where(n => File.Exists(Path.Combine(directory, n + ".json"))));

    public static long TotalBytes(string data, SyncProfile profile, CancellationToken token)
    {
        if (profile.Roots().Any(p => !Directory.Exists(p))) throw new IOException("Folder offline.");
        return checked(Size(data, token) + profile.Roots().Sum(p => Size(p, token)));
    }

    public async Task<CapacityReport> CapacityAsync(CancellationToken token)
    {
        var local = await workspace.ScanAsync(token);
        var baseline = filter.Included(await state.LoadAsync(token));
        var categories = new Dictionary<string, long>
        {
            ["Source folders (including excluded)"] = Profile.Roots().Sum(p => Size(p, token)),
            ["Private Git"] = 0, ["Offline history"] = 0, ["Recovery copies"] = 0, ["Maintenance copies"] = 0,
            ["Staging"] = 0, ["Indexes and settings"] = 0
        };
        Size(directory, token, info =>
        {
            var name = Path.GetRelativePath(directory, info.FullName).Split(Path.DirectorySeparatorChar);
            var category = name[0] switch
            {
                "repository" => "Private Git",
                "history" when name.Length > 1 && name[1] != "index" => "Offline history",
                "recovery-backups" => "Recovery copies",
                "maintenance-backups" => "Maintenance copies",
                "staging" => "Staging",
                _ => "Indexes and settings"
            };
            categories[category] += info.Length;
        });
        var total = categories.Values.Sum();
        var path = Path.Combine(directory, "usage.json");
        var now = DateTimeOffset.UtcNow;
        var samples = File.Exists(path) ? await JsonFiles.ReadAsync<StorageSample[]>(path, token) : [];
        samples = samples.Where(x => x.Date.UtcDateTime.Date < now.UtcDateTime.Date).TakeLast(89)
            .Append(new StorageSample(now, total)).ToArray();
        await JsonFiles.WriteAsync(path, samples, token);
        var policy = Profile.Policy ?? new();
        var outgoing = policy.ReceiveOnly ? 0 : local.Where(x => baseline.Files.GetValueOrDefault(x.Key)?.Fingerprint != x.Value).Sum(x => x.Value.Length);
        var branch = baseline.Files.Values.Sum(e => e.Parts.Sum(p => p.Length));
        var settings = Limits;
        return new(categories.Select(c => new UsageLine(c.Key, c.Value)).ToArray(),
            local.OrderByDescending(c => c.Value.Length).Take(30).Select(c => new UsageLine(c.Key, c.Value.Length)).ToArray(),
            samples, total, new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace, outgoing,
            checked(settings.ReserveBytes + 3 * outgoing), branch, settings.Threshold(branch));
    }

    internal async Task<string?> BudgetNoticeAsync(CancellationToken token)
    {
        var limits = Limits;
        if (limits.BudgetMB == 0) return null;
        var bytes = (await state.LoadAsync(token)).Files.Values.Sum(e => e.Parts.Sum(p => p.Length));
        var threshold = limits.Threshold(bytes);
        return threshold == 0 ? null : $"Stored baseline has reached {threshold}% of your {limits.BudgetMB:N0} MB budget. Review Storage.";
    }

    public Task<RepositoryStats> AnalyzeAsync(CancellationToken token) => repository.AnalyzeAsync(token);
    public Task OptimizeAsync(CancellationToken token) => repository.OptimizeAsync(token);

    public async Task<long> ProviderBytesAsync(CancellationToken token)
    {
        if (!Uri.TryCreate(Profile.RemoteUrl, UriKind.Absolute, out var remote) || remote.Scheme != "https" || !remote.IsDefaultPort)
            throw new IOException("Provider reporting requires a supported HTTPS host.");
        var provider = remote.Host switch { "github.com" => "github", "gitlab.com" => "gitlab", "codeberg.org" => "codeberg",
            _ => throw new IOException("Use your provider dashboard for hosted usage.") };
        var slug = remote.AbsolutePath.Trim('/');
        if (slug.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) slug = slug[..^4];
        if (!System.Text.RegularExpressions.Regex.IsMatch(slug, @"\A[\w.-]+(/[\w.-]+)+\z") ||
            slug.Split('/').Any(s => s is "." or "..") || provider != "gitlab" && slug.Split('/').Length != 2)
            throw new IOException("Unsupported repository path.");
        var endpoint = provider == "gitlab" ? $"projects/{Uri.EscapeDataString(slug)}?statistics=true" : "repos/" + slug;
        var response = provider == "codeberg" ? await Codeberg.UsageAsync(directory, slug, token) :
            await new ProviderCli(directory).RunAsync(provider, ["api", "--hostname", remote.Host, endpoint], null, false, null, token);
        if (response.ExitCode != 0) throw new IOException("Usage unavailable. Check browser sign-in and repository permissions.");
        return ParseUsage(provider, response.Output);
    }

    internal static long ParseUsage(string provider, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var item = doc.RootElement;
        if (provider == "gitlab" && !item.TryGetProperty("statistics", out item))
            throw new IOException("Repository statistics are unavailable.");
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(provider == "gitlab" ? "repository_size" : "size", out var value)
            || !value.TryGetInt64(out var bytes) || bytes < 0) throw new IOException("No hosted size was returned.");
        return checked(bytes * (provider == "gitlab" ? 1 : 1024));
    }
}

public sealed partial class GitRepository
{
    internal async Task<RepositoryStats> AnalyzeAsync(CancellationToken token)
    {
        await RefreshAsync(token);
        if (remoteHead == null) throw new IOException("Sync the branch first.");
        var log = await RevisionsAsync(token);
        var stats = new Dictionary<string, (int Count, long Bytes, long Largest)>();
        var seen = new HashSet<(string, string)>();
        var previous = new Dictionary<string, HistoricalFile>();
        foreach (var rev in log.Reverse())
        {
            var files = await IndexAsync(rev.Id, token);
            foreach (var (path, file) in files)
            {
                if (previous.GetValueOrDefault(path) == file) continue;
                var old = stats.GetValueOrDefault(path);
                stats[path] = (old.Count + 1, checked(old.Bytes + (seen.Add((path, file.Identity)) ? file.Length : 0)), Math.Max(old.Largest, file.Length));
            }
            previous = files;
        }
        var objects = await RunAsync(["cat-file", "--batch-all-objects", "--batch-check=%(objecttype) %(objectsize) %(objectname)"], token);
        var large = objects.Output.Split('\n').Where(l => l.StartsWith("blob ", StringComparison.Ordinal)).Select(l => l.Split(' '))
            .Where(f => long.Parse(f[1]) >= 40_000_000).OrderByDescending(f => long.Parse(f[1])).Take(20)
            .Select(f => $"{long.Parse(f[1])/1e6:N1} MB   {f[2][..12]}").ToArray();
        return new(log.Count, log[^1].Time, stats.OrderByDescending(s => s.Value.Bytes)
            .Select(s => $"{s.Value.Bytes/1e6:N2} MB    {s.Value.Count} versions    peak {s.Value.Largest/1e6:N2} MB    {s.Key}").ToArray(), large);
    }

    internal async Task OptimizeAsync(CancellationToken token)
    {
        if (ProfileLease?.CanWrite != true) throw new IOException("Exclusive access required.");
        await InitializeAsync(token);
        SafeFileSystem.RejectReparsePoints(root + ".owner");
        if (await File.ReadAllTextAsync(root + ".owner", token) != OwnerIdentity) throw new IOException("Cache ownership changed.");
        await RunAsync(["fsck", "--full", "--no-dangling"], token);
        await RunAsync(["repack", "-a", "-d", "--keep-unreachable"], token);
        await RunAsync(["fsck", "--full", "--no-dangling"], token);
    }
}
