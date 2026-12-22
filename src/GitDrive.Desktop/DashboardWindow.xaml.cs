using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class DashboardWindow : Window
{
    private readonly ProfileHost host;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool releasing, ready;
    private Card[] cards = [];
    private sealed class Card(MainWindow window, ProfileHost host) : INotifyPropertyChanged
    {
        public int LastActivity = -1;
        public string? LastName;
        public MainWindow Window => window;
        private readonly DriveProfile initial = host.Store.Get(window.ProfileId);
        private DriveProfile Profile => host.Store.List.Profiles.FirstOrDefault(p => p.Id == window.ProfileId) ?? initial;
        public string Name => Profile.Name;
        public string Color => Profile.Color;
        public string State => host.Held && window.Running && !window.NeedsReview && !window.Transferring
            ? "Paused globally" : window.DashboardStatus;
        public string Description => $"{window.Provider}   ·   {window.Direction}   ·   {(host.IsPreview ? @"E:\GitDrive\Files\" + Name : window.Location)}";
        public string Detail => window.ProgressInfo is { Stage.Length: > 0 } progress
            ? $"{progress.Stage}   {progress.File}   {progress.NetworkRate}"
            : window.LastRun is { } done ? $"{done.Files:N0} files   ·   Last run {done.Time.LocalDateTime:g}   ·   {done.Bytes/1e6:N2} MB in {done.Seconds:N1}s" : "No completed passes yet";
        public string Toggle => window.Running ? "Pause" : "Resume";
        public Visibility Expanded => host.Preferences.Compact ? Visibility.Collapsed : Visibility.Visible;
        public Visibility Working => window.ProgressInfo?.Stage.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public bool Unknown => window.ProgressInfo?.Total == 0;
        public double Percent => window.ProgressInfo is { Total: > 0 } p ? p.Done * 100d / p.Total : 0;
        public bool Connected => window.Connected;
        public bool CanToggle => Connected && !window.Busy && !Profile.Disabled && !Profile.AwaitingReview;
        public bool CanSync => CanToggle && window.Running && !host.Held && !window.NeedsReview;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this, new(null));
        public override string ToString() => Name;
    }

    private sealed record Entry(Card Card, TimelineEntry Item)
    {
        public override string ToString() => $"{Card.Name}    {Item.Summary}    {Item.Action}  {Item.Relative}";
    }

    internal DashboardWindow(ProfileHost host)
    {
        this.host = host;
        InitializeComponent();
        var p = host.Preferences;
        Theme.ItemsSource = new[] { "Windows", "Light", "Dark" };
        Theme.SelectedItem = p.Theme;
        Scale.ItemsSource = new[] { 85, 100, 110, 125, 150 };
        Scale.SelectedItem = p.Scale;
        Compact.IsChecked = p.Compact;
        From.Text = p.QuietStart;
        Until.Text = p.QuietEnd;
        foreach (var kind in Enum.GetValues<Alert>())
        {
            var label = kind switch
            {
                Alert.LowSpace => "Low disk space", Alert.Budget => "Storage budget or quota",
                Alert.Disconnected => "Drive disconnected", Alert.Reconnected => "Drive reconnected",
                Alert.Update => "Update available after check", Alert.Authentication => "Authentication problem",
                Alert.Review => "Safety review required", Alert.Conflict => "Conflicts preserved",
                Alert.Completed => "Sync completed", _ => "Sync failed"
            };
            Alerts.Children.Add(new CheckBox { Content = label, Tag = kind, IsChecked = p.Alerts.Contains(kind), Margin = new Thickness(0,5,14,5) });
        }
        ByKind.ItemsSource = new[] { "All events", "Errors and warnings" }.Concat(Enum.GetNames<SyncEventKind>());
        ByKind.SelectedIndex = 0;
        Width = Math.Clamp(p.Width, MinWidth, Math.Max(MinWidth, SystemParameters.WorkArea.Width));
        Height = Math.Clamp(p.Height, MinHeight, Math.Max(MinHeight, SystemParameters.WorkArea.Height));
        if (p.Left is double left && p.Top is double top && SystemParameters.WorkArea.Contains(new Point(left + 100, top + 20)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        if (host.IsPreview)
        {
            ShowInTaskbar = ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = Top = -20000;
        }
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape && !e.Handled) Close();
        };
        timer.Tick += (_, _) => RefreshRows();
        IsVisibleChanged += (_, _) => { if (IsVisible) timer.Start(); else timer.Stop(); };
        Closing += (_, args) =>
        {
            if (releasing) return;
            args.Cancel = true;
            Remember();
            Hide();
        };
        Pages.SelectionChanged += (_, e) => { if (e.OriginalSource == Pages) RefreshActivity(); };
        ready = true;
    }

    internal void Remember()
    {
        if (host.IsPreview || !IsLoaded) return;
        try
        {
            var bounds = RestoreBounds;
            if (bounds.IsEmpty) return;
            host.SaveDashboard(host.Preferences with { Width = bounds.Width, Height = bounds.Height, Left = bounds.Left,
                Top = bounds.Top, Selected = (Cards.SelectedItem as Card)?.Window.ProfileId });
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }
    internal void Release() { releasing = true; timer.Stop(); Close(); }

    private static double Speed(MainWindow w)
    {
        var t = w.ProgressInfo;
        if (t == null || t.Stage.Length == 0) return 0;
        if (t.Rate > 0) return t.Rate;
        var rate = t.NetworkRate?.Split(' ');
        if (rate?.Length != 2 || !double.TryParse(rate[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) return 0;
        return value * (rate[1] switch { "KiB/s" => 1024d, "MiB/s" => 1048576d, "GiB/s" => 1073741824d, _ => 1d });
    }

    internal void RefreshRows()
    {
        var current = host.Profiles;
        if (!cards.Select(c => c.Window).SequenceEqual(current))
        {
            var id = (Cards.SelectedItem as Card)?.Window.ProfileId ?? host.Preferences.Selected;
            cards = current.Select(w => new Card(w, host)).ToArray();
            Cards.ItemsSource = cards;
            Cards.SelectedItem = cards.FirstOrDefault(c => c.Window.ProfileId == id) ?? cards.FirstOrDefault();
            ByProfile.ItemsSource = new object[] { "All profiles" }.Concat(cards);
            ByProfile.SelectedIndex = 0;
        }
        foreach (var card in cards) card.Refresh();
        var pending = current.Select(w => w.Planned).ToArray();
        Uploads.Text = pending.Sum(items => items.Count(c => c.Action == "Upload")).ToString("N0");
        Downloads.Text = pending.Sum(items => items.Count(c => c.Action == "Download")).ToString("N0");
        Rate.Text = $"{current.Sum(Speed)/1e6:N2} MB/s";
        Metrics.Visibility = host.Preferences.Compact ? Visibility.Collapsed : Visibility.Visible;
        var state = host.Held ? host.Preferences.PausedUntil == DateTimeOffset.MaxValue ? "Paused globally" :
            $"Paused until {host.Preferences.PausedUntil?.LocalDateTime:g}" :
            $"{current.Count(w => w.Running)} enabled   ·   {current.Count(w => w.NeedsReview || w.Indicator == SyncIndicator.Error)} need attention";
        Summary.Text = $"{cards.Length} profiles   ·   {state}";
        AllSync.IsEnabled = !host.Held;
        if (ActivityTab.IsSelected && cards.Any(c => c.LastActivity != c.Window.ActivityVersion || c.LastName != c.Name))
            RefreshActivity();
    }

    private void RefreshActivity()
    {
        if (!ready || !ActivityTab.IsSelected) return;
        foreach (var c in cards) { c.LastActivity = c.Window.ActivityVersion; c.LastName = c.Name; }
        var profile = ByProfile.SelectedItem as Card;
        var kind = ByKind.SelectedItem as string;
        var day = ByDay.SelectedDate;
        var query = Query.Text.Trim();
        var rows = cards.Where(c => profile == null || c == profile).SelectMany(c => c.Window.Events.Select(x => new Entry(c, x)))
            .Where(x => day == null || x.Item.Event.Time.LocalDateTime.Date == day)
            .Where(x => kind switch
            {
                null or "All events" => true,
                "Errors and warnings" => x.Item.Event.Kind is not (SyncEventKind.Started or SyncEventKind.Completed or SyncEventKind.Paused or SyncEventKind.Resolved or SyncEventKind.Update or SyncEventKind.Reconnected),
                _ => x.Item.Event.Kind.ToString() == kind
            })
            .Where(x => query.Length == 0 || x.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Item.Event.Time).ToArray();
        if (Events.ItemsSource is Entry[] before && before.SequenceEqual(rows)) return;
        var selected = Events.SelectedItem;
        Events.ItemsSource = rows;
        Events.SelectedItem = selected;
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e) => RefreshActivity();
    private void Search_Changed(object sender, TextChangedEventArgs e) => RefreshActivity();
    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        ByProfile.SelectedIndex = ByKind.SelectedIndex = 0;
        Query.Text = "";
        ByDay.SelectedDate = null;
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Card card } button || !host.Profiles.Contains(card.Window)) return;
        Cards.SelectedItem = card;
        var w = card.Window;
        try
        {
            switch (button.Tag)
            {
                case "Show": w.ShowWindow(); break;
                case "Folder": w.OpenFolder(); break;
                case "Repo": w.BrowseRemote(); break;
                case "Sync": if (card.CanSync) w.RequestSync(); break;
                case "Pause": if (card.CanToggle) await w.ToggleAsync(); break;
                case "Options": w.EditConnection(); break;
            }
            RefreshRows();
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }

    private void Manage_Click(object sender, RoutedEventArgs e) => (Cards.SelectedItem as Card)?.Window.EditConnection();
    private void Pause_Click(object sender, RoutedEventArgs e) { host.Hold(DateTimeOffset.MaxValue); RefreshRows(); }
    private void Resume_Click(object sender, RoutedEventArgs e) { host.Hold(null); RefreshRows(); }
    private void Timed_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Minutes.Text, out var minutes) || minutes is < 1 or > 10080)
        { Feedback.Text = "Use 1–10080 minutes."; return; }
        host.Hold(DateTimeOffset.UtcNow.AddMinutes(minutes));
        RefreshRows();
    }
    private void SyncAll_Click(object sender, RoutedEventArgs e) => host.SyncAll();
    private void Folders_Click(object sender, RoutedEventArgs e)
    {
        var connected = cards.Where(c => c.Connected).ToList();
        if (System.Windows.MessageBox.Show(this, $"Open {connected.Count} profile folders in Explorer?", "Open folders",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            foreach (var card in connected) card.Window.OpenFolder();
    }

    private void OnEntry(Action<Entry> action)
    {
        if (Events.SelectedItem is not Entry entry || !host.Profiles.Contains(entry.Card.Window))
        { Feedback.Text = "Select an activity entry first."; return; }
        try { action(entry); }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }
    private void Reveal_Click(object sender, RoutedEventArgs e) => OnEntry(entry =>
        entry.Card.Window.RevealFile(entry.Item.Relative ?? throw new IOException("Select a file activity entry.")));
    private void Folder_Click(object sender, RoutedEventArgs e) => OnEntry(entry => entry.Card.Window.OpenFolder());
    private void Retry_Click(object sender, RoutedEventArgs e) => OnEntry(entry =>
    {
        if (entry.Card.CanSync) entry.Card.Window.RequestSync();
        else Feedback.Text = "Resume this profile or review pending changes first.";
    });
    private void Copy_Click(object sender, RoutedEventArgs e) => OnEntry(entry =>
    {
        var error = entry.Card.Window.LastFailure;
        if (error.Length == 0) { Feedback.Text = "No current failure for this profile."; return; }
        if (System.Windows.MessageBox.Show(this, "Error details may include local paths and repository addresses. Copy to the clipboard?",
            "Copy error", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Clipboard.SetText(error);
    });
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.SaveFileDialog { FileName = "GitDrive-activity.txt", Filter = "Text|*.txt" };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            using var output = new StreamWriter(new FileStream(picker.FileName, FileMode.CreateNew));
            foreach (var line in Events.Items.Cast<Entry>().Select(e => $"Profile {Array.IndexOf(cards, e.Card)+1}    {e.Item.Summary}").Distinct())
                output.WriteLine(line);
            Feedback.Text = "Filtered event summaries exported.";
        }
        catch (Exception) { Feedback.Text = "Choose a new file in a writable folder."; }
    }
    private void Compact_Click(object sender, RoutedEventArgs e) => Save(false);
    private void Save_Click(object sender, RoutedEventArgs e) => Save(true);
    private void Save(bool all)
    {
        try
        {
            var p = host.Preferences with { Compact = Compact.IsChecked == true };
            if (all) p = p with { Theme = (string)Theme.SelectedItem, Scale = (int)Scale.SelectedItem,
                QuietStart = From.Text.Trim(), QuietEnd = Until.Text.Trim(),
                Enabled = Alerts.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (Alert)c.Tag).ToArray() };
            host.SaveDashboard(p);
            Feedback.Text = "Portable preferences saved.";
            RefreshRows();
        }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }
    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        try { Feedback.Text = await host.CheckUpdateAsync(); }
        catch (Exception) { Feedback.Text = "Cannot check releases. Check network access or open GitHub Releases."; }
    }
    private void Releases_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://github.com/myTselectionPublic/GitDrive/releases") { UseShellExecute = true }); }
        catch (Exception ex) { Feedback.Text = ex.Message; }
    }
}
