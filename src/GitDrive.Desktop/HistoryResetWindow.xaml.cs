using System;
using System.Windows;
using GitDrive.Application;

namespace GitDrive.Desktop;

public partial class HistoryResetWindow : Window
{
    private readonly string branch;
    public string ConfirmedBranch => ConfirmationBox.Text;

    public HistoryResetWindow(HistoryResetPreview preview)
    {
        InitializeComponent();
        branch = preview.Branch;
        DetailsText.Text = $"Repository: {preview.RemoteUrl}\nBranch: {preview.Branch}\nFiles to retain: {preview.Files}\nConflicts preserved: {preview.Conflicts}\nCommits: {preview.PreviousCommits} → 1\nPrepared commit: {preview.NewCommit[..12]}";
        PromptText.Text = $"Type {branch} to confirm:";
    }

    private void Confirmation_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (ConfirmButton is not null) ConfirmButton.IsEnabled = string.Equals(ConfirmationBox.Text, branch, StringComparison.Ordinal);
    }
    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
