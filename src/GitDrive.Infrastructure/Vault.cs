using GitDrive.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GitDrive.Infrastructure;

// The session lease serializes use and cleanup of this disposable plaintext cache.
internal sealed class VaultSpool : IDisposable
{
    internal string Root { get; }
    internal VaultSpool(string data)
    {
        Root = Path.Combine(data,"vault-staging");
        SafeFileSystem.RejectReparsePoints(Root);
        if (Directory.Exists(Root)) StorageInspector.RemoveTree(Root);
        Directory.CreateDirectory(Root);
    }
    public void Dispose()
    {
        try { if (Directory.Exists(Root)) StorageInspector.RemoveTree(Root); }
        catch (IOException) { } // Busy files are retried under the next exclusive lease.
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed record CipherObject(string Id, List<PartInfo> Parts);
internal sealed record VaultMap(string Format, Manifest Snapshot, Dictionary<string,CipherObject> Objects, string[] Recipients)
{
    internal const string PathName = ".gitdrive/manifest.age";
    internal const string Protocol = "gitdrive-age-v1";
    internal static readonly JsonSerializerOptions Json = new(JsonFiles.Options) { WriteIndented = false };
    internal static string Part(string id, int index) => $".gitdrive/objects/{id}/part-{index:D6}.bin";

    internal static HashSet<string> Paths(string tree)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in tree.Split('\0',StringSplitOptions.RemoveEmptyEntries))
        {
            var sep = line.IndexOf('\t');
            var path = line[(sep+1)..];
            if (sep < 0 || !line.StartsWith("100644 blob ",StringComparison.Ordinal) ||
                path is not (PathName or RepositoryLayout.RecoveryGuide or RepositoryLayout.RecoveryScript) &&
                !Regex.IsMatch(path,@"\A\.gitdrive/objects/[a-f0-9]{32}/part-[0-9]{6}\.bin\z") ||
                !paths.Add(path) || paths.Count > 400000)
                throw new InvalidDataException("Encrypted profiles require an empty branch or an encrypted GitDrive snapshot.");
        }
        if (!paths.Contains(PathName)) throw new InvalidDataException("Encrypted manifest missing.");
        return paths;
    }

    internal void Validate(HashSet<string> paths, AgeIdentity identity)
    {
        if (Format != Protocol || Snapshot == null || Objects == null || Recipients == null ||
            !Recipients.Contains(identity.Recipient) || Recipients.Length != 1)
            throw new InvalidDataException("Unexpected encrypted profile or recipient list.");
        Snapshot.Validate();
        var hashes = Snapshot.Files.Values.Select(e=>e.Sha256).ToHashSet();
        if (!hashes.SetEquals(Objects.Keys)) throw new InvalidDataException("Inconsistent encrypted snapshot.");
        var ids = new HashSet<string>();
        foreach (var item in Objects.Values)
        {
            if (item?.Id == null || !Guid.TryParseExact(item.Id,"N",out _) || !ids.Add(item.Id) ||
                item.Parts is not { Count: > 0 and <= 100000 }) throw new InvalidDataException("Invalid encrypted locator.");
            for (int i=0;i<item.Parts.Count;i++)
            {
                var p = item.Parts[i];
                if (p == null || p.Length is <= 0 or > StorageFormat.PartSize || !Manifest.IsHash(p.Sha256) ||
                    !paths.Remove(Part(item.Id,i))) throw new InvalidDataException("Invalid encrypted part.");
            }
        }
        paths.ExceptWith([PathName,RepositoryLayout.RecoveryGuide,RepositoryLayout.RecoveryScript]);
        if (paths.Count != 0) throw new InvalidDataException("Unexpected encrypted data.");
    }
}

public sealed partial class GitRepository
{
    internal AgeIdentity? Encryption { get; init; }
    private VaultMap? previousMap;

    private async Task<VaultMap> ReadMapAsync(string revision, string tree, CancellationToken token)
    {
        var paths = VaultMap.Paths(tree);
        var file = PathRules.Resolve(root,VaultMap.PathName);
        SafeFileSystem.RejectReparsePoints(file);
        // Materialize only the encrypted manifest while indexing historical snapshots.
        await RunAsync(["restore","--source="+revision,"--worktree","--",VaultMap.PathName],token);
        if (new FileInfo(file).Length > 128000000) throw new InvalidDataException("Encrypted manifest too large.");
        await using var input = File.OpenRead(file);
        using var buffer = new MemoryStream();
        await Encryption!.Open(s=>input.CopyToAsync(s,token),buffer,token);
        buffer.Position=0;
        var map = await JsonSerializer.DeserializeAsync<VaultMap>(buffer,VaultMap.Json,token)
            ?? throw new InvalidDataException("Invalid encrypted manifest.");
        map.Validate(paths,Encryption);
        return map;
    }

    private async Task<Manifest> CheckoutVaultAsync(string revision,string tree,CancellationToken token)
    {
        previousMap = null;
        var map = await ReadMapAsync(revision,tree,token);
        ClearUnwantedFiles(VaultMap.Paths(tree));
        await RunAsync(["reset","--hard",revision],token);
        foreach (var entry in map.Snapshot.Files.Values.DistinctBy(e=>e.Sha256))
        {
            var obj = map.Objects[entry.Sha256];
            await content.ReceiveAsync(entry,Encryption!,async sink =>
            {
                for (int i=0;i<obj.Parts.Count;i++)
                {
                    var path = PathRules.Resolve(root,VaultMap.Part(obj.Id,i));
                    SafeFileSystem.RejectReparsePoints(path);
                    await using var input = File.OpenRead(path);
                    var part = obj.Parts[i];
                    if (input.Length != part.Length || await Hashing.StreamAsync(input,token) != new Fingerprint(part.Sha256,part.Length))
                        throw new InvalidDataException("Encrypted object failed verification.");
                    input.Position=0;
                    await input.CopyToAsync(sink,token);
                }
            },token);
        }
        previousMap = map;
        return map.Snapshot;
    }

    private async Task<string> StageVaultAsync(Manifest manifest,CancellationToken token)
    {
        var identity = Encryption!;
        if (identity.Locked) throw new IOException("Profile locked.");
        var recipients = new[]{identity.Recipient};
        var known = previousMap?.Snapshot.Files.Values.DistinctBy(e=>e.Sha256).ToDictionary(e=>e.Sha256);
        var objects = new Dictionary<string,CipherObject>();
        var keep = new HashSet<string>(StringComparer.Ordinal) { VaultMap.PathName, RepositoryLayout.RecoveryGuide, RepositoryLayout.RecoveryScript };
        foreach (var entry in manifest.Files.Values.DistinctBy(e=>e.Sha256))
        {
            CipherObject obj;
            if (known?.TryGetValue(entry.Sha256,out var old)==true && entry.SameRepresentation(old))
                obj = previousMap!.Objects[entry.Sha256];
            else
            {
                var id = Guid.NewGuid().ToString("N");
                var dir = Path.GetDirectoryName(PathRules.Resolve(root,VaultMap.Part(id,0)))!;
                SafeFileSystem.RejectReparsePoints(dir);
                Directory.CreateDirectory(dir);
                using var parts = new SplittingWriteStream(dir,StorageFormat.PartSize);
                await identity.Seal(s=>content.SendAsync(entry,s,token),parts,recipients,token);
                parts.Finish();
                obj = new(id,parts.Parts);
            }
            objects.Add(entry.Sha256,obj);
            for (int i=0;i<obj.Parts.Count;i++) keep.Add(VaultMap.Part(obj.Id,i));
        }
        ClearUnwantedFiles(keep);
        var map = new VaultMap(VaultMap.Protocol,manifest,objects,recipients);
        var path = PathRules.Resolve(root,VaultMap.PathName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeFileSystem.RejectReparsePoints(path);
        if (previousMap == null || !JsonSerializer.SerializeToUtf8Bytes(previousMap,VaultMap.Json)
            .SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(map,VaultMap.Json)))
        {
            await using var file = File.Create(path);
            await identity.Seal(s=>JsonSerializer.SerializeAsync(s,map,VaultMap.Json,token),file,recipients,token);
            if (file.Length>128000000) throw new IOException("Encrypted manifest exceeds the reader limit.");
        }
        else
        {
            // A historical index lookup may have replaced just the worktree manifest.
            await RunAsync(["restore","--source=HEAD","--worktree","--",VaultMap.PathName],token);
        }
        await WriteRecoveryResourceAsync("VAULT.md",RepositoryLayout.RecoveryGuide,token);
        await WriteRecoveryResourceAsync("vault.ps1",RepositoryLayout.RecoveryScript,token);
        await RunAsync(["add","--force","--all","--","."],token);
        var tree = (await RunAsync(["write-tree"],token)).Output.Trim();
        var listing = (await RunAsync(["ls-tree","-r","-z",tree],token)).Output;
        if (!keep.SetEquals(VaultMap.Paths(listing))) throw new IOException("Unexpected encrypted tree.");
        previousMap = map;
        return tree;
    }
}

public sealed partial class ObjectStore
{
    internal async Task SendAsync(FileEntry entry,Stream sink,CancellationToken token)
    {
        await EnsureCachedAsync(entry,token);
        for (int i=0;i<entry.Parts.Count;i++)
        {
            var path=PartPath(ObjectDirectory(entry.Sha256),i);
            SafeFileSystem.RejectReparsePoints(path);
            await using var input=File.OpenRead(path);
            var part=entry.Parts[i];
            if (await Hashing.StreamAsync(input,token)!=new Fingerprint(part.Sha256,part.Length))
                throw new InvalidDataException("Upload cache failed verification.");
            input.Position=0;
            await input.CopyToAsync(sink,token);
        }
    }

    internal async Task ReceiveAsync(FileEntry entry,AgeIdentity identity,Func<Stream,Task> feed,CancellationToken token)
    {
        var temp=SpoolCleanup.Create(staging,"cache-");
        try
        {
            Directory.CreateDirectory(temp);
            using var parts=new SplittingWriteStream(temp,entry.Encoding=="gzip"?StorageFormat.PartSize:StorageFormat.CompressionThreshold);
            await identity.Open(feed,parts,token);
            parts.Finish();
            if (!parts.Parts.SequenceEqual(entry.Parts)) throw new InvalidDataException("Decrypted file failed verification.");
            await InstallCacheAsync(temp,entry,token);
        }
        finally { await CleanupAsync(temp); SpoolCleanup.Forget(temp); }
    }
}
