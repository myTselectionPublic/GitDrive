using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed class SnapshotCopy
{
    private readonly LocalWorkspace source;
    private readonly IReadOnlyDictionary<string,Fingerprint> plan;
    private readonly SyncProfile destination;
    private readonly string data;
    public int Count => plan.Count;
    public long Bytes => plan.Values.Sum(f=>f.Length);
    public IEnumerable<string> Paths => plan.Keys;

    private SnapshotCopy(LocalWorkspace workspace,IReadOnlyDictionary<string,Fingerprint> files,SyncProfile profile,string directory)
    {
        source=workspace;
        plan=files;
        destination=profile;
        data=directory;
    }

    public static void CheckSource(string source,string state) => Separate(source,state);

    private static void Separate(string first,string second)
    {
        var a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)) + Path.DirectorySeparatorChar;
        var b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)) + Path.DirectorySeparatorChar;
        if (a.StartsWith(b,StringComparison.OrdinalIgnoreCase) || b.StartsWith(a,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose separate source, destination and data locations.");
    }

    public static async Task<SnapshotCopy> ReviewAsync(string folder,SyncProfile profile,string data,CancellationToken token)
    {
        profile.Validate(data);
        Separate(folder,data);
        Separate(folder,profile.Folder);
        if (profile.TrustedBare) Separate(folder,profile.RemoteUrl);
        if (Directory.Exists(profile.Folder) || File.Exists(profile.Folder))
            throw new IOException("Choose a local destination folder that does not yet exist.");
        if (profile.Sources is { Length: >0 }) throw new IOException("Copy a single folder at a time.");
        var workspace = new LocalWorkspace(folder,createIfMissing:false);
        var files = await workspace.ScanAsync(token);
        if (files.Count == 0) throw new IOException("No files to copy.");
        return new(workspace,files,profile,data);
    }

    private void Check(IReadOnlyDictionary<string,Fingerprint> actual)
    {
        if (plan.Count != actual.Count || plan.Any(p=>!actual.TryGetValue(p.Key,out var value) || value != p.Value))
            throw new IOException("Contents changed or verification failed. Check both locations before retrying.");
    }

    public async Task CopyAsync(AgeIdentity? identity,CancellationToken token)
    {
        AgeIdentity.Require(destination,identity);
        var tmp = Path.Combine(data,"copy-"+Guid.NewGuid().ToString("N"));
        SafeFileSystem.RejectReparsePoints(tmp);
        Directory.CreateDirectory(tmp);
        try
        {
            GitRepository Repository(string name,ObjectStore store) => new(Path.Combine(tmp,name),destination.RemoteUrl,
                destination.Branch,destination.GitUsername,store,destination.CredentialProvider){Encryption=identity};
            var upload = new ObjectStore(Path.Combine(tmp,"upload"),Path.Combine(tmp,"capture"));
            var writer = Repository("upload",upload);
            await writer.RequireEmptyRemoteAsync(token);
            var snapshot = new Manifest();
            foreach (var (name,expected) in plan)
                snapshot.Files.Add(name,await upload.CaptureAsync(source.ResolveSource(name),expected,token));
            snapshot.Validate();
            Check(await source.ScanAsync(token));
            if (Directory.Exists(destination.Folder)) throw new IOException("Destination folder already exists.");
            await writer.RequireEmptyRemoteAsync(token);
            if (!await writer.PublishAsync(snapshot,token)) throw new IOException("Destination changed. Copy stopped.");
            var download = new ObjectStore(Path.Combine(tmp,"verify"),Path.Combine(tmp,"check"));
            var received = await Repository("verify",download).RefreshAsync(token);
            Check(received.Files.ToDictionary(p=>p.Key,p=>p.Value.Fingerprint));
            if (Directory.Exists(destination.Folder)) throw new IOException("Destination folder already exists.");
            var local = new LocalWorkspace(destination.Folder,createIfMissing:true);
            await local.ApplyAsync(received,new Dictionary<string,Fingerprint>(),download,token);
            Check(await local.ScanAsync(token));
            Check(await source.ScanAsync(token));
        }
        finally { StorageInspector.RemoveTree(tmp); }
    }
}

public sealed partial class GitRepository
{
    internal async Task RequireEmptyRemoteAsync(CancellationToken token)
    {
        await InitializeAsync(token);
        if (!string.IsNullOrWhiteSpace((await RunAsync(["ls-remote","origin"],token)).Output) ||
            !(await RefreshAsync(token)).IsUninitialized)
            throw new IOException("Copy requires a new repository without branches or tags.");
    }
}
