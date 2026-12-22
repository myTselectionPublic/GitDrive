using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GitDrive.Infrastructure;

public sealed record UpdatePackage(string Tag, string Notes, string FileName, long Size, string Digest)
{
    internal const string Source = "https://github.com/myTselectionPublic/GitDrive/releases/download/";
    public Uri Url => new(Source + Tag + "/" + FileName);
    public bool Installer => FileName.EndsWith(".paf.exe", StringComparison.Ordinal);

    public static UpdatePackage[] Parse(string json, bool portableApps, bool previews)
    {
        using var doc = JsonDocument.Parse(json);
        var releases = new List<(Version Version, bool Preview, UpdatePackage Package)>();
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            var pre = release.GetProperty("prerelease").GetBoolean();
            if (release.GetProperty("draft").GetBoolean() || pre && !previews) continue;
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            if (!Regex.IsMatch(tag, @"\A\d+\.\d+\.\d+(?:-[a-zA-Z0-9.]+)?\z") ||
                (!pre && tag.Contains('-')) || !Version.TryParse(tag.Split('-')[0], out var version)) continue;
            var name = portableApps ? $"GitDrivePortable_{tag}_English.paf.exe" : $"GitDrive-{tag}-win-x64.zip";
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != name ||
                    asset.GetProperty("browser_download_url").GetString() != Source + tag + "/" + name ||
                    !asset.TryGetProperty("digest", out var hash) || hash.GetString() is not string digest ||
                    !Regex.IsMatch(digest, @"\Asha256:[0-9a-f]{64}\z")) continue;
                var size = asset.GetProperty("size").GetInt64();
                if (size is < 1 or > 2_000_000_000) continue;
                var notes = release.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
                releases.Add((version, pre, new(tag, notes, name, size, digest[7..])));
            }
        }
        return releases.OrderByDescending(r => r.Version).ThenBy(r => r.Preview).Select(r => r.Package).ToArray();
    }

    private static HttpClient Client()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(35), MaxResponseContentBufferSize = 4_000_000 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GitDrive/1");
        return client;
    }

    public static async Task<UpdatePackage[]> FetchAsync(bool installer, bool previews, CancellationToken token)
    {
        using var http = Client();
        return Parse(await http.GetStringAsync("https://api.github.com/repos/myTselectionPublic/GitDrive/releases?per_page=30", token), installer, previews);
    }

    public async Task<string> DownloadAsync(string data, IProgress<double> progress, CancellationToken token)
    {
        using var client = Client();
        using var first = await client.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token);
        if (first.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.SeeOther) ||
            first.Headers.Location is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" } location ||
            location.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
            throw new IOException("Unexpected GitHub release download location.");
        using var response = await client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(token);
        return await StoreAsync(data, source, progress, token);
    }

    internal async Task<string> StoreAsync(string data, Stream input, IProgress<double> progress, CancellationToken token)
    {
        if (FileName != Path.GetFileName(FileName) || FileName.Contains(':') || FileName.Contains('/') || FileName.Contains('\\'))
            throw new InvalidDataException("Invalid package name.");
        var dir = Path.Combine(data, "updates");
        SafeFileSystem.RejectReparsePoints(dir);
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, FileName);
        SafeFileSystem.RejectReparsePoints(target);
        if (File.Exists(target))
        {
            await using var existing = await OpenVerifiedAsync(target, token);
            progress.Report(100);
            return target;
        }
        var temp = Path.Combine(dir, "download-" + Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[262144];
                long total = 0;
                int percent = -1;
                while (await input.ReadAsync(buffer, token) is int read && read > 0)
                {
                    if ((total += read) > Size) throw new InvalidDataException("Download exceeds published length.");
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    var next = (int)(100L * total / Size);
                    if (next != percent) progress.Report(percent = next);
                }
                output.Flush(true);
                if (total != Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != Digest)
                    throw new InvalidDataException("Package length or SHA-256 mismatch.");
            }
            File.Move(temp, target);
            return target;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public async Task<FileStream> OpenVerifiedAsync(string file, CancellationToken token)
    {
        SafeFileSystem.RejectReparsePoints(file);
        var stream = File.OpenRead(file);
        try
        {
            if (stream.Length != Size || Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)) != Digest)
                throw new InvalidDataException("Package verification failed. Review cached downloads.");
            stream.Position = 0;
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    public static IEnumerable<string> Downloads(string data)
    {
        var dir = Path.Combine(data, "updates");
        SafeFileSystem.RejectReparsePoints(dir);
        if (!Directory.Exists(dir)) return [];
        return Directory.EnumerateFiles(dir).Where(p => Regex.IsMatch(Path.GetFileName(p),
            @"\A(?:download-[0-9a-f]{32}\.partial|GitDrive-[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.]+)?-win-x64\.zip|GitDrivePortable_[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.]+)?_English\.paf\.exe)\z"));
    }
}
