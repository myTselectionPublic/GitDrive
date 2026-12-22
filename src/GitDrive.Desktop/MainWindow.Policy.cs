using System;
using System.IO;
using System.Linq;
using System.Windows;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private SyncPolicy policy = new();
    private BackupFolder[] sources = [];

    private string DirectionLabel => policy.Mode switch
    {
        SyncMode.Backup => "Backup only · folder to branch",
        SyncMode.Download => "Download only · branch to folder",
        SyncMode.MirrorToRemote => "Mirror · folder to branch",
        SyncMode.MirrorToLocal => "Mirror · branch to folder",
        _ => "Two-way sync"
    };

    private void CheckRoots(SyncProfile profile)
    {
        host?.Store.CheckFolder(ProfileId, profile.Folder);
        foreach (var source in profile.Sources ?? []) host?.Store.CheckFolder(ProfileId, source.Folder);
    }

    private void WirePolicy()
    {
        WireSchedule();
        options.Direction.SelectionChanged += (_, _) => DescribePolicy();
        options.Timing.SelectionChanged += (_, _) => DescribePolicy();
        options.AddSource.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose existing backup folders", Multiselect = true };
            if (picker.ShowDialog(DialogOwner) == true)
                foreach (var folder in picker.FolderNames)
                    options.SourceList.Items.Add(new BackupFolder(new DirectoryInfo(folder).Name, folder));
            DescribePolicy();
        };
        options.AddPath.Click += (_, _) =>
        {
            try
            {
                var folder = ResolveFolder(options.SourcePath.Text.Trim());
                if (!Directory.Exists(folder)) throw new IOException("Select an existing folder.");
                options.SourceList.Items.Add(new BackupFolder(new DirectoryInfo(folder).Name, folder));
                options.SourcePath.Clear();
                options.PolicyHint.Text = "Apply to save the folder.";
            }
            catch (Exception ex) { options.PolicyHint.Text = ex.Message; }
        };
        options.RemoveSource.Click += (_, _) =>
        {
            if (options.SourceList.SelectedIndex >= 0) options.SourceList.Items.RemoveAt(options.SourceList.SelectedIndex);
            DescribePolicy();
        };
        options.SavePolicy.Click += ApplyPolicy;
        LoadPolicy();
    }

    private void LoadPolicy()
    {
        LoadSchedule();
        options.Direction.SelectedIndex = (int)policy.Mode;
        options.Timing.SelectedIndex = (int)policy.Timing;
        options.Minutes.Text = policy.IntervalMinutes.ToString();
        options.PreviewSync.IsChecked = policy.Preview;
        options.Includes.Text = policy.Includes;
        options.SelectedFolders.Text = policy.Folders;
        options.SourceList.Items.Clear();
        foreach (var source in sources) options.SourceList.Items.Add(source);
        DescribePolicy();
    }

    private void DescribePolicy()
    {
        var mode = (SyncMode)options.Direction.SelectedIndex;
        options.Minutes.IsEnabled = options.Timing.SelectedIndex == (int)SyncTiming.Interval;
        options.BackupPanel.Visibility = mode == SyncMode.Backup || options.SourceList.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        options.AddPath.IsEnabled = options.AddSource.IsEnabled = mode == SyncMode.Backup;
        options.DirectionHelp.Text = (mode switch
        {
            SyncMode.Backup => "Upload local files. Keep branch-only files and leave local files unchanged.",
            SyncMode.Download => "Download branch files. Keep local-only files and never push.",
            SyncMode.MirrorToRemote => "Make the branch match the local folder. Review branch deletions and replacements first.",
            SyncMode.MirrorToLocal => "Make the local folder match the branch. Review local deletions and replacements first.",
            _ => "Exchange changes in both directions. Keep both versions when edits conflict."
        }) + (options.Timing.SelectedIndex switch
        {
            1 => " The first run waits one interval. Sync now runs immediately.",
            4 => " Choose triggers in Schedule & limits.",
            3 => " Set local times in Schedule & limits.",
            2 => " Only Sync now starts a pass.",
            _ => " File changes trigger sync and periodic scans check for missed changes."
        });
    }

    private async void ApplyPolicy(object sender, RoutedEventArgs e)
    {
        if (Busy || switching) return;
        var resume = worker is not null;
        BeginMaintenance();
        try
        {
            var minutes = policy.IntervalMinutes;
            if (options.Timing.SelectedIndex == (int)SyncTiming.Interval && !int.TryParse(options.Minutes.Text, out minutes))
                throw new ArgumentException("Enter a whole number of minutes.");
            var next = new SyncPolicy((SyncMode)options.Direction.SelectedIndex, (SyncTiming)options.Timing.SelectedIndex,
                minutes, options.PreviewSync.IsChecked == true, options.Includes.Text, options.SelectedFolders.Text, ReadSchedule());
            var roots = options.SourceList.Items.Cast<BackupFolder>().ToArray();
            var updated = (saved ?? new SyncProfile("https://example.invalid/setup", "gitdrive",
                ResolveFolder(options.FolderBox.Text.Trim()))) with { Policy = next, Sources = roots };
            updated.Validate(dataDirectory);
            CheckRoots(updated);
            if (worker is not null) await worker.FinishCurrentPassAsync(lifetime.Token);
            await StopAsync();
            if (saved is not null)
            {
                await SaveConnectionAsync(updated);
                saved = updated;
            }
            policy = next;
            sources = roots;
            options.PolicyHint.Text = saved is null ? "Ready. Connect this profile to save." : "Settings saved for this profile.";
        }
        catch (Exception ex) { options.PolicyHint.Text = ex.Message; return; }
        finally { EndMaintenance(); }
        if (resume && !exiting) await StartAsync();
    }
}
