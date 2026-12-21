using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace GitDrive.Desktop;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitDrive");
            var index = Array.IndexOf(e.Args, "--data-dir");
            if (index >= 0)
            {
                if (index + 1 >= e.Args.Length) throw new ArgumentException("--data-dir needs a path.");
                directory = Path.GetFullPath(e.Args[index + 1]);
            }
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant())))[..24];
            instance = new Mutex(true, @"Local\GitDrive-" + key, out var created);
            if (!created) throw new IOException("GitDrive is already running for this profile. Open it from the system tray.");
            string? smokeOutput = null;
            index = Array.IndexOf(e.Args, "--smoke-test");
            if (index >= 0) smokeOutput = Path.GetFullPath(e.Args[index + 1]);
            var window = new MainWindow(directory, e.Args.Contains("--no-start") || smokeOutput is not null, smokeOutput);
            MainWindow = window;
            if (smokeOutput is not null)
            {
                window.ShowInTaskbar = false;
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = -20000;
                window.Top = -20000;
            }
            window.Show();
            if (e.Args.Contains("--background") && smokeOutput is null) window.Hide();
        }
        catch (Exception exception)
        {
            System.Windows.MessageBox.Show(exception.Message, "GitDrive", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.Dispose();
        base.OnExit(e);
    }
}
