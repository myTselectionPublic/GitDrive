using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

internal sealed partial class ProfileHost(PortableProfiles store, bool preview = false, string? launcher = null) : IDisposable
{
    internal PortableProfiles Store { get; } = store;
    internal TransferQueue Queue { get; } = new() { Limit = store.List.Parallel };
    private readonly Dictionary<Guid, MainWindow> windows = new();
    private readonly Dictionary<Guid, Forms.NotifyIcon> trays = new();
    private readonly DesktopIcons icons = new();
    private bool exiting;
    internal OptionsWindow Options { get; } = new();
    internal static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitDrive");
    private StartupShortcut Shortcut => new(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Store.Data, launcher ?? Environment.ProcessPath!, true);

    internal void Launch(bool background, bool noStart)
    {
        LoadDashboard();
        CheckInterruptedUpdate();
        if (!preview) _ = StartupCheckAsync();
        if (Store.List.Profiles.Length == 0) Store.Add("Personal");
        var first = true;
        foreach (var p in Store.List.Profiles.OrderByDescending(p => p.Id == Preferences.Selected).ThenByDescending(p => p.Connection is not null))
        {
            Open(p, noStart || p.Disabled || p.AwaitingReview || (background && !p.Startup), !background && first);
            first = false;
        }
        RefreshIcons();
    }

    private MainWindow Open(DriveProfile p, bool paused, bool show)
    {
        var window = new MainWindow(Store.State(p.Id), paused, null, this, p.Id, p.Draft);
        windows.Add(p.Id, window);
        if (!show)
        {
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.Loaded += HideAfterLoad;
            void HideAfterLoad(object sender, RoutedEventArgs e)
            {
                window.Loaded -= HideAfterLoad;
                window.Hide();
                window.Left = Math.Max(0, (SystemParameters.WorkArea.Width - window.Width) / 2);
                window.Top = Math.Max(0, (SystemParameters.WorkArea.Height - window.Height) / 2);
                window.ShowInTaskbar = true;
                window.ShowActivated = true;
            }
        }
        window.Show();
        RefreshIcons();
        return window;
    }

    internal async Task LoadTransferAsync(string path, bool restore)
    {
        if (windows.Values.Any(w => w.Busy || (restore && w.Running)))
            throw new IOException("Finish open operations and pause all profiles before restoring settings.");
        var imported = Store.ImportSettings(path, restore);
        if (restore)
        {
            try { if (!preview && Shortcut.Apply()) Shortcut.Apply(false); }
            catch (Exception ex) { System.Windows.MessageBox.Show("Settings restored. Check the Windows Startup shortcut. " + ex.Message, "GitDrive"); }
            restoringPreferences = true;
            await StopForShutdownAsync();
            System.Windows.Application.Current.Shutdown();
            return;
        }
        foreach (var item in imported) Open(item, true, false);
        RefreshIcons();
    }

    internal MainWindow Window(Guid id) => windows[id];
    internal MainWindow Add(string name, SyncProfile? copy = null) => Open(Store.Add(name, copy), true, false);
    internal void NewRepository(MainWindow owner)
    {
        try
        {
            var name = "Repository " + Guid.NewGuid().ToString("N")[..6];
            var next = Add(name);
            next.EditConnection();
            next.CreateInProfile();
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(owner, ex.Message, "New profile"); }
    }

    internal async Task<MainWindow> ImportAsync(string source, string name)
    {
        var previous = new StartupShortcut(Environment.GetFolderPath(Environment.SpecialFolder.Startup), source, Environment.ProcessPath!);
        if (!preview && previous.Exists) throw new IOException("Turn off Start at Windows sign-in in the original app, then quit it before importing.");
        DriveProfile imported;
        try { imported = await Store.ImportAsync(source, name); }
        catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
        {
            throw new IOException("The old profile is still in use. Quit GitDrive from its tray menu before importing.", ex);
        }
        return Open(imported, true, false);
    }

    internal void Rename(Guid id, string name)
    {
        Store.Rename(id, name);
        windows[id].UpdateName(Store.Get(id).Name);
        RefreshIcons();
    }

    internal async Task RemoveAsync(Guid id)
    {
        var window = windows[id];
        if (window.Busy || window.Running) throw new IOException("Pause this profile and finish any open operations first.");
        if (Store.Get(id).Startup) SetStartup(id, false);
        Store.Remove(id);
        windows.Remove(id);
        await window.ExitAsync();
        if (windows.Count == 0) Add("Personal");
        RefreshIcons();
    }

    internal bool StartupEnabled(Guid id) => !preview && Store.Get(id).Startup && Shortcut.Apply();

    internal void SetStartup(Guid id, bool enabled)
    {
        var old = Store.Get(id).Startup;
        Store.Startup(id, enabled);
        try { Shortcut.Apply(Store.List.Profiles.Any(p => p.Startup)); }
        catch { Store.Startup(id, old); throw; }
        foreach (var pair in windows) pair.Value.UpdateStartup(Store.Get(pair.Key).Startup);
    }

    internal void Manage(MainWindow owner)
    {
        if (exiting) return;
        owner.EditConnection();
    }

    internal void NotifySync(MainWindow window, string title, string message)
    {
        if (!preview && trays.TryGetValue(Store.List.SeparateIcons ? window.ProfileId : Guid.Empty, out var tray))
            tray.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Warning);
    }

    internal void NotifyReview(MainWindow window)
    {
        Notify(window, Alert.Review, "Review unusual changes in Sync safety.");
    }

    internal static SyncIndicator Combined(IEnumerable<SyncIndicator> states) =>
        states.OrderByDescending(s => s switch
        {
            SyncIndicator.Error => 5, SyncIndicator.Review => 4, SyncIndicator.Syncing => 3,
            SyncIndicator.Paused => 2, SyncIndicator.Current => 1, _ => 0
        }).FirstOrDefault();

    private void PopulateMenu(Forms.ContextMenuStrip menu, Guid id)
    {
        foreach (var old in menu.Items.Cast<Forms.ToolStripItem>().ToArray()) old.Dispose();
        menu.Items.Clear();
        menu.Items.Add("All profiles…", null, (_, _) => ShowDashboard());
        menu.Items.Add("Sync all", null, (_, _) => SyncAll());
        menu.Items.Add(Held ? "Resume all" : "Pause all", null, (_, _) => Hold(Held ? null : DateTimeOffset.MaxValue));
        menu.Items.Add("Manage profiles...", null, (_, _) => Manage(id == Guid.Empty ? windows.Values.First() : windows[id]));
        foreach (var pair in windows.Where(p => id == Guid.Empty || p.Key == id))
        {
            var w = pair.Value;
            var profile = Store.Get(pair.Key);
            var item = new Forms.ToolStripMenuItem((profile.Symbol + " " + profile.Name).Trim().Replace("&", "&&") + " - " + DesktopIcons.Describe(w.Indicator).Text);
            item.ForeColor = System.Drawing.ColorTranslator.FromHtml(profile.Color);
            item.DropDownItems.Add("Show GitDrive", null, (_, _) => w.ShowWindow());
            item.DropDownItems.Add("Open folder", null, (_, _) => w.OpenFolder());
            item.DropDownItems.Add("Sync now", null, (_, _) => w.RequestSync()).Enabled = w.Running && !w.Busy;
            item.DropDownItems.Add(w.Running ? "Pause" : "Resume", null, async (_, _) => await w.ToggleAsync()).Enabled = w.Connected && !w.Busy;
            menu.Items.Add(item);
        }
        menu.Items.Add("Prepare for safe removal…", null, async (_, _) => await PrepareAsync(false));
        menu.Items.Add("Sync all and exit", null, async (_, _) => await PrepareAsync(true));
        menu.Items.Add("Quit all profiles", null, async (_, _) => await QuitAsync());
    }

    internal void CheckTrayLayout()
    {
        if (!preview) throw new InvalidOperationException();
        foreach (var separate in new[] { false, true, false })
        {
            Store.Icons(separate);
            RefreshIcons();
            if (trays.Count != (separate ? windows.Count : 1)) throw new IOException("Wrong number of profile icons.");
            foreach (var (id, tray) in trays)
            {
                PopulateMenu(tray.ContextMenuStrip!, id);
                if (tray.ContextMenuStrip!.Items.Count != (separate ? 8 : windows.Count + 7))
                    throw new IOException("Wrong number of tray controls.");
            }
        }
    }

    internal void RefreshIcons()
    {
        if (exiting || windows.Count == 0) return;
        var ids = Store.List.SeparateIcons ? windows.Keys.ToArray() : new[] { Guid.Empty };
        foreach (var old in trays.Keys.Except(ids).ToArray())
        {
            DisposeTray(trays[old]);
            trays.Remove(old);
        }
        foreach (var id in ids)
        {
            if (!trays.TryGetValue(id, out var tray))
            {
                var menu = new Forms.ContextMenuStrip();
                tray = new Forms.NotifyIcon { ContextMenuStrip = menu };
                trays.Add(id, tray);
                menu.Opening += (_, e) =>
                {
                    PopulateMenu(menu, id);
                    e.Cancel = false;
                };
                tray.DoubleClick += (_, _) =>
                {
                    if (id != Guid.Empty) windows[id].ShowWindow();
                    else if (windows.Count == 1) windows.Values.First().ShowWindow();
                    else ShowDashboard();
                };
            }
            var state = id == Guid.Empty ? Combined(windows.Values.Select(w => w.Indicator)) : windows[id].Indicator;
            if (Held && state is SyncIndicator.Current or SyncIndicator.Ready) state = SyncIndicator.Paused;
            var caption = id == Guid.Empty ? $"GitDrive ({windows.Count})" : Store.Get(id).Name;
            tray.Text = caption + (Held ? " · global pause · " : " - ") + DesktopIcons.Describe(state).Text;
            tray.Icon = icons.Get(state).Tray;
            tray.Visible = !preview;
        }
    }

    internal Task StopForShutdownAsync()
    {
        if (!restoringPreferences) dashboard?.Remember();
        exiting = true;
        Options.Hide();
        return Task.WhenAll(windows.Values.ToArray().Select(w => w.ExitAsync()));
    }

    private Task PrepareAsync(bool sync) => exiting || Options.Working ? Task.CompletedTask :
        MainWindow.PrepareExitAsync(windows.Values.ToArray(), sync, async () =>
        {
            await StopForShutdownAsync();
            System.Windows.Application.Current.Shutdown();
        });

    private async Task QuitAsync()
    {
        if (exiting) return;
        if (Options.Working) { Options.Activate(); return; }
        if (windows.Values.Any(w => w.Preparing) || !MainWindow.ConfirmQuit()) return;
        await StopForShutdownAsync();
        System.Windows.Application.Current.Shutdown();
    }

    private static void DisposeTray(Forms.NotifyIcon tray)
    {
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
    }

    public void Dispose()
    {
        dashboard?.Release();
        Options.Release();
        foreach (var tray in trays.Values) DisposeTray(tray);
        icons.Dispose();
        Store.Dispose();
    }
}
