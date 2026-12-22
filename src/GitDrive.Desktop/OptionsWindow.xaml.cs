using System;
using System.Windows;
using System.Windows.Controls;

namespace GitDrive.Desktop;

public partial class OptionsWindow : Window
{
    private bool disposing;

    internal void Release()
    {
        disposing = true;
        Close();
    }

    internal OptionsWindow()
    {
        InitializeComponent();
        Done.Click += (_, _) => Hide();
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Hide(); };
        Closing += (_, args) =>
        {
            if (disposing) return;
            args.Cancel = true;
            Hide();
        };
    }

    internal void SetAvailable(bool connected, bool running, bool busy)
    {
        Storage.IsEnabled = History.IsEnabled = Repair.IsEnabled = Removal.IsEnabled = connected;
        PauseSettings.IsEnabled = running && !busy;
        StartButton.IsEnabled = !busy && !running;
        StartButton.Content = running ? "Syncing enabled" : connected ? "Resume syncing" : "Connect and start";
        Tabs.IsEnabled = !busy;
    }
}
