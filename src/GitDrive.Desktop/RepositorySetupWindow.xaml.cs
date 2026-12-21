using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class RepositorySetupWindow : Window
{
    private readonly IRepositoryProvisioner provisioner;
    private readonly Action<string> validateFolder;
    private readonly CancellationTokenSource cancellation;
    private HostedAccount? account;
    private bool busy;
    private bool closeWhenIdle;
    private bool openedBrowser;
    private Task? operation;
    public CreatedRepository? Created { get; private set; }
    public string Folder => FolderBox.Text.Trim();
    public Task Completion => operation ?? Task.CompletedTask;
    private string Provider => (string)((ComboBoxItem)ProviderBox.SelectedItem).Tag;

    public RepositorySetupWindow(IRepositoryProvisioner provisioner, string folder, bool separateProfile, Action<string> validateFolder, CancellationToken lifetime)
    {
        this.provisioner = provisioner;
        this.validateFolder = validateFolder;
        cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        InitializeComponent();
        FolderBox.Text = folder;
        if (separateProfile) IntroText.Text = "Create a separate GitDrive profile. Your existing connection keeps its folder and repository.";
        UpdateToolText();
        Closed += (_, _) => cancellation.Dispose();
    }

    private void Provider_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (AccountText is null) return;
        account = null;
        AccountText.Text = "Not signed in";
        StatusText.Text = "Sign in to continue.";
        CodePanel.Visibility = Visibility.Collapsed;
        UpdateToolText();
        UpdateControls();
    }
    private void UpdateToolText()
    {
        if (Provider == "codeberg")
        {
            DownloadButton.Visibility = Visibility.Collapsed;
            ToolText.Text = "Codeberg is for free software contributors. Its usual private allowance is 100 MB. Avoid media backups. Git Credential Manager requests broad account access in your browser.";
            return;
        }
        var bundled = NativeTools.HasBundle();
        DownloadButton.Visibility = bundled ? Visibility.Collapsed : Visibility.Visible;
        ToolText.Text = bundled
            ? $"Git and the official {(Provider == "github" ? "GitHub" : "GitLab")} tools are included. No separate installation is needed."
            : Provider == "github"
                ? "Development build: browser sign-in requires GitHub CLI (gh) on PATH. The complete Windows package includes it."
                : "Development build: browser sign-in requires GitLab CLI (glab) on PATH. The complete Windows package includes it.";
    }
    private void Details_Changed(object sender, TextChangedEventArgs e) { if (CreateButton is not null) UpdateControls(); }
    private void UpdateControls()
    {
        ProviderBox.IsEnabled = SignInButton.IsEnabled = NameBox.IsEnabled = FolderBox.IsEnabled = BrowseButton.IsEnabled = PrivateBox.IsEnabled = !busy;
        CreateButton.IsEnabled = !busy && account is not null && !string.IsNullOrWhiteSpace(NameBox.Text) && !string.IsNullOrWhiteSpace(FolderBox.Text);
        CancelButton.Content = busy ? "Cancel operation" : "Cancel";
    }
    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        operation = SignInAsync();
        await operation;
    }
    private async Task SignInAsync()
    {
        if (busy) return;
        busy = true;
        openedBrowser = false;
        account = null;
        CodePanel.Visibility = Visibility.Collapsed;
        StatusText.Text = "Complete sign-in and authorize access in your browser…";
        UpdateControls();
        try
        {
            var prompt = new Progress<BrowserSignInPrompt>(value =>
            {
                if (!busy || cancellation.IsCancellationRequested) return;
                CodeText.Text = value.Code ?? "";
                CodePanel.Visibility = Visibility.Visible;
                if (!openedBrowser)
                {
                    openedBrowser = true;
                    OpenGitHubSignIn();
                }
            });
            account = await provisioner.SignInAsync(Provider, prompt, cancellation.Token);
            AccountText.Text = $"Signed in as {account.Username} on {ProviderCli.Host(account.Provider)}";
            StatusText.Text = "Review the account, name, visibility and folder, then create your repository.";
            CodeText.Clear();
            CodePanel.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException) { StatusText.Text = "Sign-in cancelled."; }
        catch (Exception exception) { StatusText.Text = exception.Message; }
        finally { FinishOperation(); }
    }
    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        operation = CreateAsync();
        await operation;
    }
    private async Task CreateAsync()
    {
        if (busy || account is null) return;
        try
        {
            HostedRepositoryProvisioner.ValidateName(NameBox.Text.Trim());
            validateFolder(Folder);
        }
        catch (Exception exception) { StatusText.Text = exception.Message; return; }
        busy = true;
        StatusText.Text = "Creating and verifying your repository…";
        UpdateControls();
        try
        {
            Created = await provisioner.CreateAsync(account, new(NameBox.Text.Trim(), PrivateBox.IsChecked == true), cancellation.Token);
        }
        catch (OperationCanceledException) { StatusText.Text = "Creation cancelled. Check your account in the browser before retrying; the repository may already exist."; }
        catch (Exception exception) { StatusText.Text = exception.Message; }
        finally { FinishOperation(); }
        if (Created is not null) DialogResult = true;
    }
    private void FinishOperation()
    {
        busy = false;
        UpdateControls();
        if (closeWhenIdle && Created is null) Close();
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) => RequestClose();
    public void RequestClose()
    {
        if (!busy) { Close(); return; }
        closeWhenIdle = true;
        StatusText.Text = "Cancelling…";
        cancellation.Cancel();
    }
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        e.Cancel = true;
        RequestClose();
    }
    private void Download_Click(object sender, RoutedEventArgs e)
    {
        try { OpenUrl(ProviderCli.DownloadUrl(Provider)); }
        catch (Exception) { StatusText.Text = "Open " + ProviderCli.DownloadUrl(Provider) + " in your browser to install the provider tool."; }
    }
    private void OpenSignIn_Click(object sender, RoutedEventArgs e) => OpenGitHubSignIn();
    private void OpenGitHubSignIn()
    {
        try { OpenUrl("https://github.com/login/device"); }
        catch (Exception) { StatusText.Text = "Open https://github.com/login/device in your browser and enter the displayed code."; }
    }
    private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose your GitDrive folder" };
        if (picker.ShowDialog(this) == true) FolderBox.Text = picker.FolderName;
    }
}
