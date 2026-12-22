using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Threading.Tasks;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class App : System.Windows.Application
{
    private Mutex? instance;
    private ProfileHost? host;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Appearance.Apply(new DashboardSettings(Theme: "Light"));
        try
        {
            var verifyIndex = Array.IndexOf(e.Args, "--verify-tools");
            if (verifyIndex >= 0)
            {
                if (verifyIndex + 1 >= e.Args.Length) throw new ArgumentException("--verify-tools needs a report path.");
                var report = Path.GetFullPath(e.Args[verifyIndex + 1]);
                try
                {
                    Task.Run(async () =>
                    {
                        PortableUpgrade.AuditTools(AppContext.BaseDirectory);
                        var result = await NativeToolDiagnostics.RunAsync(Path.GetDirectoryName(report)!);
                        await JsonFiles.WriteAsync(report, result);
                    }).GetAwaiter().GetResult();
                    Shutdown(0);
                }
                catch (Exception exception)
                {
                    Task.Run(() => JsonFiles.WriteAsync(report, new { success = false, error = exception.Message })).GetAwaiter().GetResult();
                    Shutdown(1);
                }
                return;
            }
            var root = PortableProfiles.ProfileRoot(AppContext.BaseDirectory);
            var directory = Path.Combine(root, "GitDriveData");
            var index = Array.IndexOf(e.Args, "--data-dir");
            if (index >= 0)
            {
                if (index + 1 >= e.Args.Length) throw new ArgumentException("--data-dir needs a path.");
                directory = Path.GetFullPath(e.Args[index + 1]);
            }
            var key = StartupShortcut.ProfileKey(directory);
            instance = new Mutex(true, @"Local\GitDrive-" + key, out var created);
            if (!created && e.Args.Contains("--background")) { Shutdown(0); return; }
            if (!created) throw new IOException("GitDrive is already running for this profile. Open it from the system tray.");
            string? smokeOutput = null;
            index = Array.IndexOf(e.Args, "--smoke-test");
            if (index >= 0) smokeOutput = Path.GetFullPath(e.Args[index + 1]);
            if (!e.Args.Contains("--data-dir") && smokeOutput is null)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                var package = Path.TrimEndingDirectorySeparator(root).Equals(
                    Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase)
                    ? null : Path.GetDirectoryName(root);
                host = new ProfileHost(new PortableProfiles(root, package, WindowsVolume.Identify),
                    launcher: package is null ? null : Path.Combine(package, "GitDrivePortable.exe"));
                host.Launch(e.Args.Contains("--background"), e.Args.Contains("--no-start"));
                return;
            }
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
            if (e.Args.Contains("--smoke-test")) Console.Error.WriteLine(exception);
            else if (!e.Args.Contains("--verify-tools")) System.Windows.MessageBox.Show(exception.Message, "GitDrive", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        if (e.Cancel) return;
        // Bound the Windows shutdown delay. A cancelled operation retains its journal.
        var stop = host?.StopForShutdownAsync() ?? (MainWindow as MainWindow)?.ExitAsync();
        if (stop is null || stop.IsCompleted) return;
        var frame = new System.Windows.Threading.DispatcherFrame();
        _ = Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(3))).ContinueWith(_ =>
            Dispatcher.BeginInvoke(() => frame.Continue = false), TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        host?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
