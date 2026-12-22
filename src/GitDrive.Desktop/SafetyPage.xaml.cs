using System;
using System.Windows;
using GitDrive.Application;

namespace GitDrive.Desktop;

public partial class SafetyPage : System.Windows.Controls.UserControl
{
    public event Action? Accepted;
    public SafetyOptions? Options { get; private set; }
    public Guid? Approval { get; private set; }
    internal SafetyReview? Review { get; }

    public SafetyPage(SafetyOptions options, SafetyReview? review)
    {
        InitializeComponent();
        Review = review;
        if (review is not null)
        {
            Settings.Visibility = Visibility.Collapsed;
            Changes.Visibility = Rescan.Visibility = Visibility.Visible;
            Changes.ItemsSource = review.Changes;
            Hint.Text = $"Sync paused. {review.Reason} Review all {review.Changes.Length} changes before continuing.";
            Confirm.Content = "Allow these changes";
            Confirm.Background = System.Windows.Media.Brushes.Sienna;
            Cancel.Content = "Stay paused";
            return;
        }
        Hint.Text = "Pause before applying unusual changes in this profile. Removing every synced file always requires review. Detection cannot identify every attack.";
        Percent.Text = options.DeletePercent.ToString();
        Count.Text = options.SuspiciousCount.ToString();
        Minutes.Text = options.WindowMinutes.ToString();
        Volume.Text = options.VolumeMB.ToString();
        Patterns.Text = options.Exclusions;
    }

    private void Rescan_Click(object sender, RoutedEventArgs e) => Accepted?.Invoke();

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        if (Review is not null) Approval = Review.Id;
        else
        {
            if (!int.TryParse(Percent.Text, out var percent) || !int.TryParse(Count.Text, out var count) ||
                !int.TryParse(Minutes.Text, out var minutes) || !int.TryParse(Volume.Text, out var volume))
            { Error.Text = "Enter whole numbers for all four thresholds."; return; }
            Options = new(percent, count, minutes, volume, Patterns.Text);
            try { Options.Patterns(); }
            catch (ArgumentException ex) { Error.Text = ex.Message; return; }
        }
        Accepted?.Invoke();
    }
}
