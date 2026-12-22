using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace GitDrive.Desktop;

public partial class ProfileBar : System.Windows.Controls.UserControl
{
    private ProfileHost host = null!;
    private MainWindow owner = null!;
    private ProfileOptions form = null!;
    private bool refreshing;
    private enum ActionKind { Add, Rename, Duplicate }
    private ActionKind action;
    internal bool Working { get; private set; }

    public ProfileBar() => InitializeComponent();

    internal void Attach(ProfileHost catalog, MainWindow window, ProfileOptions page)
    {
        host = catalog;
        owner = window;
        form = page;
        Visibility = Visibility.Visible;
    }

    private sealed record Choice(Guid Id, string Name, string Detail, string Folder, string Color);

    private void Picker_Opened(object? sender, EventArgs e) => RefreshChoices();

    private void RefreshChoices()
    {
        refreshing = true;
        try
        {
            Picker.ItemsSource = host.Store.List.Profiles.Select(p =>
            {
                var state = p.Disabled ? "Disabled" : p.Connection is null ? "Not connected" : DesktopIcons.Describe(host.Window(p.Id).Indicator).Text;
                return new Choice(p.Id, (p.Symbol + " " + p.Name).Trim(), state + (p.Startup ? "  |  Starts at sign-in" : "  |  Manual startup"),
                    p.Connection?.Folder ?? "Choose a folder to connect", p.Color);
            }).ToArray();
            Picker.SelectedValue = owner.ProfileId;
        }
        finally { refreshing = false; }
    }

    internal void Refresh()
    {
        if (host is null) return;
        RefreshChoices();
        Separate.IsChecked = host.Store.List.SeparateIcons;
        Edit.Visibility = Visibility.Collapsed;
        UpdateActions();
    }

    internal void UpdateActions()
    {
        if (host is null) return;
        State.Text = owner.Connected ? DesktopIcons.Describe(owner.Indicator).Text : "Not connected";
        Folder.IsEnabled = Duplicate.IsEnabled = owner.Connected;
        Remove.IsEnabled = !owner.Running && !owner.Busy;
        Remove.ToolTip = owner.Running ? "Pause this profile before removing it." : "Keep the local files and remote history.";
        ToolTipService.SetShowOnDisabled(Remove, true);
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (refreshing || Picker.SelectedValue is not Guid id || id == owner.ProfileId) return;
        host.Window(id).EditConnection();
        if (IsVisible) Refresh();
    }

    private async Task Run(Func<Task<MainWindow?>> work)
    {
        if (Working || owner.Busy) return;
        Working = true;
        form.IsEnabled = false;
        MainWindow? next = null;
        try { next = await work(); }
        catch (Exception ex) { form.Feedback.Text = ex.Message; }
        finally
        {
            Working = false;
            form.IsEnabled = true;
        }
        next?.EditConnection();
    }

    private void Open_Click(object sender, RoutedEventArgs e) => owner.ShowWindow();
    private void Folder_Click(object sender, RoutedEventArgs e) => owner.OpenFolder();
    private void Add_Click(object sender, RoutedEventArgs e) => Begin(ActionKind.Add);
    private void Rename_Click(object sender, RoutedEventArgs e) => Begin(ActionKind.Rename);
    private void Duplicate_Click(object sender, RoutedEventArgs e) => Begin(ActionKind.Duplicate);
    private void Cancel_Click(object sender, RoutedEventArgs e) => Edit.Visibility = Visibility.Collapsed;

    private string AvailableName(string prefix)
    {
        var name = prefix;
        for (var n = 2; host.Store.List.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
            name = prefix + " " + n;
        return name;
    }

    private void Begin(ActionKind kind)
    {
        action = kind;
        var current = host.Store.Get(owner.ProfileId).Name;
        Apply.Content = kind == ActionKind.Rename ? "Save name" : "Create profile";
        NameBox.Text = kind switch
        {
            ActionKind.Add => AvailableName("New profile"),
            ActionKind.Duplicate => AvailableName(current[..Math.Min(current.Length, 28)] + " copy"),
            _ => current
        };
        Edit.Visibility = Visibility.Visible;
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private async void Apply_Click(object sender, RoutedEventArgs e) => await Run(() =>
    {
        var name = NameBox.Text.Trim();
        if (action == ActionKind.Rename)
        {
            host.Rename(owner.ProfileId, name);
            Refresh();
            form.Feedback.Text = "Profile renamed.";
            return Task.FromResult<MainWindow?>(null);
        }
        var template = action == ActionKind.Duplicate ? host.Store.Get(owner.ProfileId).Connection : null;
        return Task.FromResult<MainWindow?>(host.Add(name, template));
    });

    private void Separate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            host.Store.Icons(Separate.IsChecked == true);
            host.RefreshIcons();
        }
        catch (Exception ex) { form.Feedback.Text = ex.Message; }
        Separate.IsChecked = host.Store.List.SeparateIcons;
    }

    private async void Remove_Click(object sender, RoutedEventArgs e) => await Run(async () =>
    {
        var id = owner.ProfileId;
        if (System.Windows.MessageBox.Show(host.Options, $"Remove {host.Store.Get(id).Name} from the list? Local files, private state and repository history will be kept.",
            "Remove profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return null;
        await host.RemoveAsync(id);
        return host.Window(host.Store.List.Profiles.First().Id);
    });

    private async void Import_Click(object sender, RoutedEventArgs e) => await Import(ProfileHost.AppData);
    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the old profile directory containing settings.json" };
        if (dialog.ShowDialog(host.Options) == true) await Import(dialog.FolderName);
    }

    private Task Import(string path) => Run(async () =>
    {
        var name = AvailableName("Imported");
        if (System.Windows.MessageBox.Show(host.Options, $"Import {name} from {path}? Disable startup and quit the original app first. The original folder is reused. Review the connection before resuming.",
            "Import profile", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return null;
        return await host.ImportAsync(path, name);
    });
}
