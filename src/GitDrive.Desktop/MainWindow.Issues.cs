using System;
using System.IO;
using System.Linq;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private sealed record Issue(string? Relative, string Reason, string Advice, string Category)
    {
        public override string ToString() => $"{Relative ?? "Profile"}    ·    {Reason}";
    }

    private void ShowIssues(SyncStatus status)
    {
        if (status.Result != null)
        {
            options.IssueList.Items.Clear();
            options.IssueAdvice.Text = "No unresolved issues in this session.";
            return;
        }
        if (!status.IsError || status.Review != null) return;
        options.IssueList.Items.Clear();
        if (status.Issues is { Length: > 0 })
            foreach (var error in status.Issues)
                options.IssueList.Items.Add(new Issue(error.Relative, error.Reason, error.Advice, "File"));
        else
        {
            var (category, advice) = status.Category switch
            {
                "LowSpace" => ("Storage", "Free disk space or review Options → Storage."),
                "Locked" => ("Access", "Close busy files and check folder permissions."),
                _ when status.Offline => ("Network", "Reconnect and check Diagnostics."),
                _ => ("Sync", "Check the original drive, repository and sign-in under Diagnostics.")
            };
            options.IssueList.Items.Add(new Issue(null, category, advice + " " + status.Message, category));
        }
        options.IssueList.SelectedIndex = 0;
    }

    private void WireIssues()
    {
        Issue? Selection() => options.IssueList.SelectedItem as Issue;
        options.IssueList.SelectionChanged += (_, _) => options.IssueAdvice.Text = Selection()?.Advice ?? "";
        options.RetryIssue.Click += (_, _) => Retry(true);
        options.RetryIssues.Click += (_, _) => Retry(false);
        void Retry(bool single)
        {
            if (single && Selection() == null) { options.Feedback.Text = "Select an issue."; return; }
            if (!Running || Busy || NeedsReview || host?.Held == true)
            { options.Feedback.Text = "Resume syncing and resolve outstanding reviews first."; return; }
            if (single && Selection()?.Relative is string name) session?.Engine.Invalidate(name);
            RequestSync();
            options.Feedback.Text = "Requested a fresh profile check.";
        }
        options.IssueFolder.Click += (_, _) =>
        {
            try
            {
                if (Selection()?.Relative is string name) RevealFile(name);
                else OpenFolder();
            }
            catch (Exception ex) { options.Feedback.Text = ex.Message; }
        };
        options.IssueExport.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.SaveFileDialog { FileName = "GitDrive-issues.txt", Filter = "Text|*.txt" };
            if (picker.ShowDialog(popupWindow) != true) return;
            try
            {
                using var output = new StreamWriter(new FileStream(picker.FileName, FileMode.CreateNew));
                foreach (var group in options.IssueList.Items.Cast<Issue>().GroupBy(i => i.Category))
                    output.WriteLine($"{group.Key}    {group.Count()}");
                options.Feedback.Text = "Issue counts exported.";
            }
            catch (Exception) { options.Feedback.Text = "Choose a new file in a writable location."; }
        };
    }
}
