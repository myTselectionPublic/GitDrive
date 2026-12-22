using System.Windows;

namespace GitDrive.Desktop;

public partial class ProfileOptions : System.Windows.Controls.UserControl
{
    internal ProfileOptions()
    {
        InitializeComponent();
        Done.Click += (_, _) => Hide();
    }

    internal void Hide()
    {
        if (IsVisible && !Profiles.Working) Window.GetWindow(this)?.Hide();
    }

    internal void SetAvailable(bool connected, bool running, bool busy)
    {
        Storage.IsEnabled = History.IsEnabled = Repair.IsEnabled = Removal.IsEnabled = connected;
        PauseSettings.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        SyncSelected.Visibility = running && Profiles.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        StartButton.IsEnabled = !busy && !running;
        StartButton.Content = connected ? "Resume syncing" : "Connect and start";
        Tabs.IsEnabled = !busy;
        Profiles.UpdateActions();
    }
}
