using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal partial class ProfilesWindow : Window
{
    private readonly ProfileHost host;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private sealed record Row(Guid Id, string Name, string State, string Startup, string Folder);
    private Guid Selected => ((Row)Rows.SelectedItem).Id;
    internal bool Working { get; private set; }

    internal ProfilesWindow(ProfileHost host, Guid initial)
    {
        InitializeComponent();
        this.host = host;
        Separate.IsChecked = host.Store.List.SeparateIcons;
        Reload(initial);
        timer.Tick += (_, _) => { if (!Working && Rows.SelectedItem is Row r) Reload(r.Id, true); };
        timer.Start();
        Closing += (_, e) => e.Cancel = Working;
        Closed += (_, _) => timer.Stop();
    }

    private string PortableProfilesPath(string path)
    {
        var relative = Path.GetRelativePath(host.Store.Root, path);
        return relative.StartsWith("Files" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? relative : path;
    }

    private void Reload(Guid id, bool retainName = false)
    {
        var name = NameBox.Text;
        var rows = host.Store.List.Profiles.Select(p => new Row(p.Id, p.Name,
            DesktopIcons.Describe(host.Window(p.Id).Indicator).Text, p.Startup ? "Yes" : "No",
            p.Connection is null ? "Set up a connection" :
            PortableProfilesPath(p.Connection.Folder))).ToArray();
        if (Rows.ItemsSource is not Row[] old || !old.SequenceEqual(rows))
            Rows.ItemsSource = rows;
        Rows.SelectedItem = rows.FirstOrDefault(r => r.Id == id) ?? rows.First();
        if (retainName) NameBox.Text = name;
        Actions();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Rows.SelectedItem is not Row r) return;
        NameBox.Text = r.Name;
        Actions();
    }

    private void Actions()
    {
        if (Rows.SelectedItem is null) return;
        var w = host.Window(Selected);
        Toggle.Content = w.Running ? "Pause" : "Resume";
        Toggle.IsEnabled = w.Connected && !w.Busy;
        Sync.IsEnabled = w.Running && !w.Busy;
        Duplicate.IsEnabled = Folder.IsEnabled = w.Connected;
    }

    private async Task Run(Func<Task> work)
    {
        if (Working) return;
        Working = true;
        Panel.IsEnabled = false;
        try { await work(); }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            Panel.IsEnabled = true;
            Working = false;
            if (Rows.SelectedItem is Row row) Reload(row.Id, true);
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is Row r) host.Window(r.Id).ShowWindow();
    }
    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        host.Window(Selected).EditConnection();
        Status.Text = "Pause to change the account or polling interval. Use a new profile for another repository, folder or branch.";
    }
    private async void Toggle_Click(object sender, RoutedEventArgs e) => await Run(host.Window(Selected).ToggleAsync);
    private void Sync_Click(object sender, RoutedEventArgs e) => host.Window(Selected).RequestSync();
    private void Folder_Click(object sender, RoutedEventArgs e) => host.Window(Selected).OpenFolder();
    private async void Add_Click(object sender, RoutedEventArgs e) => await Run(() => Create(null));
    private async void Duplicate_Click(object sender, RoutedEventArgs e) => await Run(() => Create(host.Store.Get(Selected).Connection));
    private Task Create(SyncProfile? template)
    {
        var name = NameBox.Text.Trim();
        if (Rows.SelectedItem is Row r && r.Name == name)
        {
            var prefix = template is null ? "Profile" : r.Name[..Math.Min(30, r.Name.Length)] + " copy";
            var n = 2;
            do { name = prefix + " " + n++; }
            while (host.Store.List.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }
        var window = host.Add(name, template);
        Reload(window.ProfileId);
        Status.Text = "Choose a separate folder and connect in the new window. No files or sign-in data were copied.";
        return Task.CompletedTask;
    }
    private async void Rename_Click(object sender, RoutedEventArgs e) => await Run(() =>
    {
        host.Rename(Selected, NameBox.Text);
        Reload(Selected);
        return Task.CompletedTask;
    });
    private async void Separate_Click(object sender, RoutedEventArgs e)
    {
        await Run(() =>
        {
            host.Store.Icons(Separate.IsChecked == true);
            host.RefreshIcons();
            return Task.CompletedTask;
        });
        Separate.IsChecked = host.Store.List.SeparateIcons;
    }

    private async void Remove_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var id = Selected;
        if (System.Windows.MessageBox.Show(this, $"Remove {host.Store.Get(id).Name} from this list? Local files, private state and repository history will be kept.",
            "Remove profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await host.RemoveAsync(id);
        Reload(host.Store.List.Profiles.First().Id);
        Status.Text = "Profile removed. Its files and private state were retained.";
    });

    private async void Import_Click(object sender, RoutedEventArgs e) => await Import(ProfileHost.AppData);
    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the old profile directory containing settings.json" };
        if (dialog.ShowDialog(this) == true) await Import(dialog.FolderName);
    }
    private Task Import(string path) => Run(async () =>
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || host.Store.List.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            name = "Imported";
            for (var n = 2; host.Store.List.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
                name = "Imported " + n;
        }
        if (System.Windows.MessageBox.Show(this, $"Import {name} from {path}? Disable startup and quit the original app first. The original folder is reused. Review the connection before resuming.",
            "Import profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var window = await host.ImportAsync(path, name);
        Reload(window.ProfileId);
        window.EditConnection();
        Status.Text = "Imported paused. Check the original folder, sign in if needed and resume. Keep the old copy closed.";
    });
}
