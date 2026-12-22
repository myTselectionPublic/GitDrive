using System;
using System.Collections.Generic;
using System.Diagnostics;
using ActivityEvent = GitDrive.Infrastructure.ActivityEvent;
using System.IO;
using System.Linq;
using System.Windows;
using GitDrive.Application;
using GitDrive.Core;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal sealed record TimelineEntry(Guid Profile, ActivityEvent Event, string? Relative = null, string? Action = null)
{
    internal string Summary => Event.ToString();
}

public partial class MainWindow
{
    private readonly List<TimelineEntry> recentFiles = [];
    internal string LastFailure { get; private set; } = "";
    internal bool NeedsReview => review != null;
    internal void GroupPause(DateTimeOffset? until) => worker?.PauseGroupUntil(until);
    internal string DashboardStatus => StatusText.Text;
    internal string Direction => DirectionLabel;
    internal string Location => saved?.Folder ?? "Connect a folder in Options";
    internal string Provider => repositoryUri?.Host ?? "Git";
    internal IEnumerable<TimelineEntry> Events => history.Entries.Select(item => new TimelineEntry(ProfileId, item)).Concat(recentFiles);
    internal Transfer? ProgressInfo => worker?.Monitor.Current;
    internal PendingChange[] Planned => worker?.Monitor.Pending ?? [];
    internal ActivityEvent? LastRun => history.Entries.FirstOrDefault(e => e.Kind is SyncEventKind.Completed or SyncEventKind.Conflict);
    internal void BrowseRemote() => OpenRepository_Click(this, new RoutedEventArgs());
    private void AllProfiles_Click(object sender, RoutedEventArgs e) => host?.ShowDashboard();

    internal void RevealFile(string relative)
    {
        if (saved == null) return;
        PathRules.Validate(relative);
        var source = saved.Sources?.FirstOrDefault(s => relative.StartsWith(s.Alias + "/", StringComparison.Ordinal));
        var target = source == null ? PathRules.Resolve(saved.Folder, relative) :
            PathRules.Resolve(source.Folder, relative[(source.Alias.Length + 1)..]);
        SafeFileSystem.RejectReparsePoints(target);
        if (!File.Exists(target)) throw new IOException("That file is no longer available. Open the profile folder instead.");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            { UseShellExecute = false, ArgumentList = { "/select,", target } });
    }

    internal int ActivityVersion { get; private set; }
    internal void RecordUpdate() => Record(SyncEventKind.Update);

    private SyncEventKind? CaptureActivity(SyncStatus status)
    {
        if (host == null) return null;
        if (status.Result is { } result)
        {
            LastFailure = "";
            var kind = result.Conflicts > 0 ? SyncEventKind.Conflict : SyncEventKind.Completed;
            var summary = new ActivityEvent(result.CompletedAt, kind, result.Files, result.Conflicts, result.LogicalBytes, result.Duration.TotalSeconds);
            recentFiles.InsertRange(0, result.Changes.Select(c => new TimelineEntry(ProfileId, summary, c.Path, c.Action)));
            if (recentFiles.Count > 1000) recentFiles.RemoveRange(1000, recentFiles.Count - 1000);
            host.Notify(this, result.Conflicts > 0 ? Alert.Conflict : Alert.Completed,
                result.Conflicts > 0 ? "Both edits were preserved. Review Conflicts." : "Synchronization completed.");
        }
        else if (status.Category == "Budget") host.Notify(this, Alert.Budget, status.Message);
        else if (status.IsError && status.Review == null)
        {
            LastFailure = status.Message;
            var kind = status.Category == "LowSpace" ? Alert.LowSpace :
                status.Message.Contains("quota", StringComparison.OrdinalIgnoreCase) || status.Message.Contains("storage or transfer limit", StringComparison.OrdinalIgnoreCase)
                ? Alert.Budget : status.Message.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                status.Message.Contains("authentication", StringComparison.OrdinalIgnoreCase) ||
                status.Message.Contains("cannot access", StringComparison.OrdinalIgnoreCase) ? Alert.Authentication : Alert.Failed;
            host.Notify(this, kind, kind switch
            {
                Alert.LowSpace => "Check free space and storage reserves.",
                Alert.Authentication => "Check your account in Diagnostics.",
                Alert.Budget => "Check storage usage and provider limits.",
                _ => "Synchronization failed. Open the profile for details."
            });
            if (kind == Alert.Authentication) return SyncEventKind.Authentication;
            if (kind == Alert.Budget) return SyncEventKind.Budget;
        }
        return null;
    }
}
