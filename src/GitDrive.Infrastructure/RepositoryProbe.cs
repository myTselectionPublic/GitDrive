using GitDrive.Core;
using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed partial class GitRepository
{
    public static async Task<(string[] Branches, bool? Initialized)> InspectAsync(string data, SyncProfile profile, bool inspect, CancellationToken token, AgeIdentity? identity = null)
    {
        profile.Validate(data);
        var path = Path.Combine(data, "probe-" + Guid.NewGuid().ToString("N"));
        var repo = new GitRepository(path, profile.RemoteUrl, profile.Branch, profile.GitUsername, credentialProvider: profile.CredentialProvider) { Encryption = identity };
        await repo.InitializeAsync(token);
        try
        {
            var listing = await repo.RunAsync(["ls-remote", "--heads", "origin"], token);
            var branches = listing.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Split("\trefs/heads/")[1].TrimEnd()).ToArray();
            if (!inspect) return (branches, null);
            if (!branches.Contains(profile.Branch)) return (branches, false);
            await repo.RunAsync(["fetch", "--depth=1", "--no-tags", "--no-recurse-submodules", "origin", "refs/heads/" + profile.Branch], token);
            var tree = await repo.RunAsync(["ls-tree", "-r", "-z", "FETCH_HEAD"], token);
            if (tree.Output.Length == 0) return (branches, false);
            if (tree.Output.Contains("\t" + VaultMap.PathName + "\0", StringComparison.Ordinal))
            {
                VaultMap.Paths(tree.Output);
                if (profile.EncryptionKey == null) throw new IOException("Import your key in Options → Encryption first.");
                if (identity != null)
                {
                    AgeIdentity.Require(profile,identity);
                    await repo.ReadMapAsync("FETCH_HEAD",tree.Output,token);
                }
                return (branches,true);
            }
            if (profile.EncryptionKey != null) throw new IOException("Choose a new empty branch for encryption.");
            var version = RepositoryLayout.ValidateTree(tree.Output);
            var json = await repo.RunAsync(["show", "FETCH_HEAD:" + RepositoryLayout.ReadableManifest], token);
            var manifest = JsonSerializer.Deserialize<Manifest>(json.Output, JsonFiles.Options) ?? throw new InvalidDataException();
            manifest.Validate();
            if (version != manifest.Version) throw new InvalidDataException("Unexpected storage version.");
            return (branches, true);
        }
        finally
        {
            StorageInspector.RemoveTree(path);
            File.Delete(path + ".owner");
        }
    }
}
