namespace GitDrive.Core;

public static class StorageFormat
{
    // Decimal MB, deliberately below common Git hosting per-object limits.
    public const long CompressionThreshold = 80_000_000;
    public const long PartSize = 50_000_000;
    public const int Version = 2;
    public const string MetadataDirectory = ".gitdrive";
}

public sealed record Fingerprint(string Sha256, long Length);
public sealed record PartInfo(long Length, string Sha256);
public sealed record FileEntry(string Sha256, long Length, string Encoding, List<PartInfo> Parts)
{
    // Runtime locator for readable raw files; never trusted from or written into JSON.
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RepositoryPath { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Fingerprint Fingerprint => new(Sha256, Length);

    public bool SameRepresentation(FileEntry other) => Fingerprint == other.Fingerprint && Encoding == other.Encoding && Parts.SequenceEqual(other.Parts);
}

public sealed class Manifest
{
    private readonly SortedDictionary<string, FileEntry> files = new(StringComparer.Ordinal);
    public string Format { get; init; } = "gitdrive";
    public int Version { get; init; } = StorageFormat.Version;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUninitialized { get; init; }
    public SortedDictionary<string, FileEntry> Files
    {
        get => files;
        init => files = value is null ? throw new InvalidDataException("Missing file map.") : new(value, StringComparer.Ordinal);
    }

    public void Validate()
    {
        if (Format != "gitdrive" || Version != StorageFormat.Version)
            throw new InvalidDataException("Unsupported GitDrive storage format. This build supports protocol v2 only; use a current-format branch and a fresh profile.");
        if (Files is null || Files.Count > 200_000)
            throw new InvalidDataException("Invalid or oversized manifest.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var representations = new Dictionary<string, FileEntry>(StringComparer.Ordinal);
        foreach (var (path, entry) in Files)
        {
            PathRules.Validate(path);
            if (Version == StorageFormat.Version && path.Split('/')[0].Equals(StorageFormat.MetadataDirectory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The top-level .gitdrive name is reserved for repository metadata. Rename that local item before using readable storage.");
            if (!seen.Add(path)) throw new InvalidDataException($"Case-colliding path: {path}");
            if (entry is null || !IsHash(entry.Sha256) || entry.Length < 0 || entry.Parts is null || entry.Parts.Count is < 1 or > 100_000)
                throw new InvalidDataException($"Invalid file metadata: {path}");
            var raw = entry.Encoding == "raw";
            if (!raw && entry.Encoding != "gzip") throw new InvalidDataException("Unknown encoding.");
            foreach (var part in entry.Parts)
                if (part is null || !IsHash(part.Sha256) || part.Length < 0 || part.Length > (raw ? StorageFormat.CompressionThreshold : StorageFormat.PartSize))
                    throw new InvalidDataException("Invalid archive part.");
            if (raw && (entry.Length > StorageFormat.CompressionThreshold || entry.Parts.Count != 1 || entry.Parts[0].Length != entry.Length))
                throw new InvalidDataException("Invalid raw object.");
            if (!raw && entry.Length <= StorageFormat.CompressionThreshold)
                throw new InvalidDataException("Only files above 80 MB use gzip.");
            if (raw && entry.Parts[0].Sha256 != entry.Sha256) throw new InvalidDataException("Invalid raw checksum.");
            if (representations.TryGetValue(entry.Sha256, out var previous) && !previous.SameRepresentation(entry))
                throw new InvalidDataException("Identical content has inconsistent archive metadata.");
            representations[entry.Sha256] = entry;
        }
        foreach (var path in Files.Keys)
        {
            var position = path.IndexOf('/');
            while (position >= 0)
            {
                if (seen.Contains(path[..position])) throw new InvalidDataException($"File/directory collision: {path}");
                position = path.IndexOf('/', position + 1);
            }
        }
    }

    public static bool IsHash(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
