using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GitDrive.Application;
using GitDrive.Core;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string activityDirectory = null!;
    private ActivityHistory history = null!;
    private DateTimeOffset? retryAt;
    private bool notifiedFailure;
    private int reviewGeneration;

    private void InitializeActivity(string directory)
    {
        activityDirectory = directory;
        history = new ActivityHistory(directory);
        try { history.Load(); }
        catch (Exception) { options.Feedback.Text = "Could not read activity history."; }
        options.Search.TextChanged += (_, _) => RefreshHistory();
        RefreshHistory();
        options.Export.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "GitDrive-diagnostics.txt", Filter = "Text files|*.txt" };
            if (dialog.ShowDialog(popupWindow) != true) return;
            try
            {
                using var output = new StreamWriter(new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write));
                output.WriteLine(VersionText.Text);
                foreach (var line in history.Search(options.Search.Text)) output.WriteLine(line);
                options.Feedback.Text = "Diagnostic report exported.";
            }
            catch (Exception) { options.Feedback.Text = "Choose a new file in a writable folder."; }
        };
        options.Reviews.SelectionChanged += (_, _) => DescribeConflict();
        options.Tabs.SelectionChanged += async (_, e) => { if (e.OriginalSource == options.Tabs && options.Conflicts.IsSelected) await LoadReviewsAsync(); };
        options.Local.Click += async (_, _) => await ResolveAsync(ConflictChoice.Local);
        options.Remote.Click += async (_, _) => await ResolveAsync(ConflictChoice.Remote);
        options.Both.Click += async (_, _) => await ResolveAsync(ConflictChoice.Both);
        progressTimer.Tick += (_, _) => UpdateTransfer();
        progressTimer.Start();
    }

    private void RefreshHistory() => options.Events.ItemsSource = history.Search(options.Search.Text);

    private void Record(SyncEventKind kind, SyncResult? result = null)
    {
        ActivityVersion++;
        try { history.Append(kind, result); }
        catch (Exception) { options.Feedback.Text = "Could not save activity. Check free disk space and permissions."; }
        RefreshHistory();
    }

    private void Track(SyncStatus status)
    {
        retryAt = status.RetryAt;
        ShowIssues(status);
        var category = CaptureActivity(status);
        var conflict = status.Result?.Conflicts > 0;
        var failed = status.IsError && status.Review is null;
        Record(category ?? status.Category switch
        {
            "Recovery" => SyncEventKind.Recovery,
            "Budget" => SyncEventKind.Budget,
            "LowSpace" => SyncEventKind.LowSpace,
            "Locked" => SyncEventKind.Locked,
            _ => status.Review is not null ? SyncEventKind.Review : status.Offline ? SyncEventKind.Offline :
            failed ? SyncEventKind.Failed : conflict ? SyncEventKind.Conflict :
            status.Result is null ? SyncEventKind.Started : SyncEventKind.Completed
        }, status.Result);
        if (conflict || (failed && !notifiedFailure))
        {
            var title = conflict ? "GitDrive preserved conflicting edits" : "GitDrive needs attention";
            var message = conflict ? "Open Options > Conflicts to review the versions." : "Check recent activity for details. GitDrive will retry.";
            tray?.ShowBalloonTip(5000, title, message, System.Windows.Forms.ToolTipIcon.Warning);
        }
        if (failed || status.Result is not null) notifiedFailure = failed;
        if (conflict) _ = LoadReviewsAsync();
        UpdateTransfer();
    }

    private void UpdateTransfer()
    {
        var monitor = worker?.Monitor;
        var pending = monitor?.Pending ?? Array.Empty<PendingChange>();
        if (!ReferenceEquals(options.Queue.ItemsSource, pending))
        {
            options.Queue.ItemsSource = pending;
            options.QueueTitle.Text = pending.Length == 0 ? "No pending changes" : $"Current plan • {pending.Length:N0} changes";
        }
        var t = monitor?.Current;
        var text = t?.Stage ?? "";
        if (retryAt is { } retry) text = $"Retrying in {Math.Max(0, Math.Ceiling((retry - DateTimeOffset.UtcNow).TotalSeconds))} seconds";
        else if (t is { Total: > 0 })
        {
            text += $"   {t.Done / (double)t.Total:P0}";
            if (t.Rate > 0) text += $"   {t.Rate / 1e6:N2} MB/s";
            else if (!string.IsNullOrEmpty(t.NetworkRate)) text += "   " + t.NetworkRate;
            var seconds = t.Rate > 0 ? (t.Total - t.Done) / t.Rate : t.SecondsLeft;
            if (seconds > 0) text += $"   ~{Math.Ceiling(seconds.Value):N0}s left";
            if (t.File is not null) text += "   " + t.File;
        }
        TransferText.Text = text;
        options.CurrentTransfer.Text = text.Length == 0 ? StatusText.Text : text;
        TransferPanel.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        TransferBar.Visibility = retryAt.HasValue ? Visibility.Collapsed : Visibility.Visible;
        TransferBar.IsIndeterminate = t is { Total: 0 } && text.Length != 0 && !retryAt.HasValue;
        TransferBar.Value = t is { Total: > 0 } ? Math.Clamp((double)t.Done / t.Total, 0, 1) : 0;
    }

    private async Task LoadReviewsAsync()
    {
        var generation = ++reviewGeneration;
        try
        {
            var list = await new ConflictLog(activityDirectory).ReadAsync();
            if (generation != reviewGeneration || exiting) return;
            options.Reviews.ItemsSource = list;
            options.Conflicts.Header = list.Count == 0 ? "Conflicts" : $"Conflicts ({list.Count})";
            options.Reviews.SelectedIndex = list.Count == 0 ? -1 : 0;
            DescribeConflict();
        }
        catch (Exception) { options.Feedback.Text = "Could not load conflict records."; }
    }

    private void DescribeConflict()
    {
        var item = options.Reviews.SelectedItem as FileConflict;
        options.Choices.IsEnabled = item is not null && saved is not null;
        static string Detail(Fingerprint? f) => f is null ? "Deleted" : $"{f.Length:N0} bytes";
        options.ConflictInfo.Text = item is null ? "No conflicts awaiting review." :
            $"Local   {Detail(item.Local)}     Remote   {Detail(item.Remote)}\nPreserved file   {item.Copy ?? item.Path}";
    }

    private async Task ResolveAsync(ConflictChoice choice)
    {
        if (Busy || saved is null || options.Reviews.SelectedItem is not FileConflict item) return;
        var deletes = choice == ConflictChoice.Local ? item.Local is null : item.Remote is null;
        var action = deletes ? "Apply the deletion" : $"Keep the {choice.ToString().ToLowerInvariant()} version";
        if (choice != ConflictChoice.Both && System.Windows.MessageBox.Show(popupWindow,
            $"{action} for {item.Path}?\n\nA verified backup will be kept in the portable profile. The next sync will publish your choice.",
            "Resolve conflict", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        maintenance = ApplyChoiceAsync(saved, item, choice);
        await maintenance;
        maintenance = null;
    }

    private async Task ApplyChoiceAsync(SyncProfile profile, FileConflict item, ConflictChoice choice)
    {
        var resume = Running;
        BeginMaintenance();
        try
        {
            if (worker is not null) await worker.FinishCurrentPassAsync(lifetime.Token);
            await StopAsync();
            if (exiting) return;
            using var operation = new SyncSession(profile, dataDirectory, identity: identity);
            var backup = await Task.Run(() => operation.ResolveAsync(item, choice, lifetime.Token));
            Record(SyncEventKind.Resolved);
            ShowStatus(new(backup is null ? "Conflict reviewed. Files kept." : "Resolution backed up in " + backup));
        }
        catch (Exception ex) { ShowStatus(new(ex.Message, true)); }
        finally { EndMaintenance(); }
        await LoadReviewsAsync();
        if (resume && !exiting) await StartAsync();
    }
}
