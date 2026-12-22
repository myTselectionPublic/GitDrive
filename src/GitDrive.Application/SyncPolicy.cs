using GitDrive.Core;

namespace GitDrive.Application;

public enum SyncMode { TwoWay, Backup, Download, MirrorToRemote, MirrorToLocal }
public enum SyncTiming { Automatic, Interval, Manual, Calendar, Events }

public sealed record SyncPolicy(SyncMode Mode = SyncMode.TwoWay, SyncTiming Timing = SyncTiming.Automatic,
    int IntervalMinutes = 60, bool Preview = false, string Includes = "", string Folders = "", RunRules? Rules = null)
{
    public bool ReceiveOnly => Mode is SyncMode.Download or SyncMode.MirrorToLocal;
    public bool SendOnly => Mode is SyncMode.Backup or SyncMode.MirrorToRemote;

    public string[] SelectedFolders()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Timing) || IntervalMinutes is < 1 or > 10080)
            throw new ArgumentException("Choose a valid mode and a schedule between 1 and 10080 minutes.");
        (Rules ?? new RunRules()).Validate(Timing);
        var folders = new SafetyOptions(Exclusions: Folders).Patterns();
        foreach (var folder in folders) PathRules.Validate(folder);
        return folders;
    }

    public MergePlan Plan(Manifest baseline, IReadOnlyDictionary<string, Fingerprint> local, Manifest remote)
    {
        if (Mode == SyncMode.TwoWay) return MergePlanner.Plan(baseline, local, remote);
        var files = new SortedDictionary<string, PlannedFile>(StringComparer.Ordinal);
        if (Mode != SyncMode.MirrorToRemote)
            foreach (var (path, entry) in remote.Files)
                files[path] = new(path, entry.Fingerprint, entry);
        if (SendOnly)
            foreach (var (path, fingerprint) in local)
                files[path] = new(path, fingerprint, null);
        return new(files, 0);
    }
}
