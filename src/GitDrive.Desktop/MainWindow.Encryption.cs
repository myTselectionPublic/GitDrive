using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;
using Microsoft.Win32;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private AgeIdentity? identity;
    private string? templateKey;
    private int lockGeneration;
    private string? verifiedKey;
    private enum Protection { Undecided, Readable, Encrypted }
    private Protection choice;
    private bool ReadyForConnection => Connected || (identity != null
        ? !identity.Locked && verifiedKey == identity.Recipient
        : !KeyLocked && choice == Protection.Readable);
    private readonly System.Windows.Threading.DispatcherTimer idleLock = new() { Interval=TimeSpan.FromSeconds(30) };

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct InputTime { public uint Size, Last; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref InputTime time);

    private void CheckBackupLocation(string path)
    {
        SafeFileSystem.RejectReparsePoints(path);
        SnapshotCopy.CheckSource(path,host?.Store.Data ?? dataDirectory);
        if (!string.IsNullOrWhiteSpace(options.FolderBox.Text))
            SnapshotCopy.CheckSource(path,ResolveFolder(options.FolderBox.Text.Trim()));
        if (host != null)
            foreach (var p in host.Store.List.Profiles)
                if (p.Connection != null)
                    foreach (var root in p.Connection.Roots()) SnapshotCopy.CheckSource(path,root);
    }
    private string? DeviceList => identity?.Recipients.Length > 1
        ? string.Join("\n",identity.Recipients.Where(k=>k!=identity.Recipient)) : null;

    private async Task PrepareKeysAsync()
    {
        if (identity == null) { RequireRecipient(); return; }
        if (saved == null && verifiedKey != identity.Recipient)
            throw new IOException("Verify an independent key backup in Options → Encryption before connecting.");
        var key = identity;
        var list = options.DeviceKeys.Text.Split('\n');
        if (saved != null) return;
        await key.SetRecipientsAsync(list,lifetime.Token);
        if (identity != key) throw new IOException("Unlock again.");
        if (saved == null)
        {
            if (key.Recipients.Length > 1 && MessageBox.Show(DialogOwner,
                "Grant read access to these public keys? Check every key with its owner first.\n\n"+string.Join("\n",key.Recipients),
                "Authorize devices", MessageBoxButton.YesNo, MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
                throw new IOException("Device authorization cancelled.");
            if (identity != key) throw new IOException("Unlock again.");
        }
    }

    private async Task MigrateAsync()
    {
        if (Busy || Running || Connected) return;
        var picker = new OpenFolderDialog { Title="Select the folder to copy from" };
        if (picker.ShowDialog(DialogOwner)!=true) return;
        BeginMaintenance();
        try
        {
            var profile = ReadProfile();
            host?.Store.EnsureAvailable(profile,true);
            await PrepareKeysAsync();
            profile = profile with { DeviceKeys = DeviceList };
            SnapshotCopy.CheckSource(picker.FolderName,host?.Store.Data ?? dataDirectory);
            options.CopyMessage.Text = "Reviewing files…";
            var copy = await SnapshotCopy.ReviewAsync(picker.FolderName,profile,dataDirectory,lifetime.Token);
            var mode = identity == null ? "READABLE • file names and contents will be public to repository readers" : "Encrypted";
            var details = string.Join("\n",copy.Paths.Take(8)) + (copy.Count>8 ? "\n…" : "");
            if (MessageBox.Show(DialogOwner,$"{mode}\n{picker.FolderName}\n→ {profile.RemoteUrl} ({profile.Branch})\n→ {profile.Folder}\n\n{copy.Count} files • {copy.Bytes:N0} bytes\n{details}\n\nCopy and verify? The remote copy may remain if verification fails.",
                "Copy to new repository",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)
            { options.CopyMessage.Text="Copy cancelled."; return; }
            options.CopyMessage.Text = "Copying and verifying the new repository…";
            await copy.CopyAsync(identity,lifetime.Token);
            RequireRecipient();
            await SaveConnectionAsync(profile);
            saved=profile;
            LockIdentity();
            options.CopyMessage.Text="Verified and connected. Review your new folder before starting sync.";
        }
        catch (Exception ex) { options.CopyMessage.Text=ex.Message; }
        finally { EndMaintenance(); }
    }
    private string KeyPath => Path.Combine(dataDirectory,"identity.age");
    private bool KeyLocked => identity == null && (saved?.EncryptionKey != null || templateKey != null || File.Exists(KeyPath));

    private string? RequireRecipient()
    {
        if (KeyLocked || identity?.Locked == true) throw new IOException("Unlock this profile under Options → Encryption.");
        if (!ReadyForConnection) throw new IOException("Choose storage protection and verify any encryption key under Options → Encryption before connecting.");
        if (saved != null) AgeIdentity.Require(saved,identity);
        return identity?.Recipient;
    }

    private void WireEncryption(bool live)
    {
        if (live) SystemEvents.SessionSwitch += SessionChanged;
        idleLock.Tick += async (_,_) =>
        {
            if (identity == null || options.IdleLock.IsChecked != true) return;
            var input = new InputTime { Size=8 };
            if (!GetLastInputInfo(ref input) || unchecked((uint)Environment.TickCount-input.Last) >= 900000)
                await LockAsync();
        };
        var o = options;
        o.ProfileContinue.Click += (_,_) => EditConnection();
        o.ReviewProtection.Click += (_,_) => o.Tabs.SelectedItem = o.EncryptionTab;
        o.ChooseEncrypted.Click += (_,_) => ChooseProtection(Protection.Encrypted);
        o.ChooseReadable.Click += (_,_) => ChooseProtection(Protection.Readable);
        o.KeyContinue.Click += (_,_) => EditConnection();
        o.CheckBackup.Click += async (_,_) => await KeyAction("check");
        o.Reprotect.Click += async (_,_) => await KeyAction("protect");
        o.Migrate.Click += async (_,_) => await MigrateAsync();
        o.NewKey.Click += async (_,_) => await KeyAction("create");
        o.LoadKey.Click += async (_,_) => await KeyAction("import");
        o.UnlockKey.Click += async (_,_) => await KeyAction("unlock");
        o.ExportKey.Click += async (_,_) => await KeyAction("export");
        o.LockKey.Click += async (_,_) => await LockAsync();
        UpdateEncryption();
    }

    private void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
            Dispatcher.InvokeAsync(LockAsync);
    }

    private void ForgetKey()
    {
        idleLock.Stop();
        lockGeneration++;
        identity?.Dispose();
        identity = null;
        options.KeyPass.Clear();
        options.KeyRepeat.Clear();
    }

    private async Task LockAsync()
    {
        var active = identity != null;
        ForgetKey();
        if (!active || exiting) return;
        while (Busy && !exiting && identity == null) await Task.Delay(150);
        if (exiting || identity != null) return;
        if (Running) await PauseAsync();
        UpdateEncryption();
        ShowStatus(new("Locked. Unlock and resume to synchronize."));
    }

    private void ChooseProtection(Protection protection)
    {
        if (Busy || Connected || identity != null || KeyLocked) return;
        choice = protection;
        options.KeyPass.Clear();
        options.KeyRepeat.Clear();
        options.KeyMessage.Text = "";
        UpdateControls();
        if (protection == Protection.Readable) EditConnection();
        else options.KeyPass.Focus();
    }

    private void UpdateEncryption()
    {
        var o = options;
        var exists = File.Exists(KeyPath);
        var draft = saved == null && identity == null && !exists;
        var ready = ReadyForConnection;
        var encrypted = identity != null || KeyLocked;
        var canChoose = draft && templateKey == null;
        o.ProfileContinue.Content = ready ? "Open connection" : "Choose encryption";
        o.ProfileNext.Text = Connected ? (encrypted ? "Encrypted repository" : "Readable repository") :
            ready ? "Next • Connect your repository" : "Next • Choose encryption before connecting";
        o.KeyHeading.Text = Connected ? "Repository encryption" : "Step 2 of 3 • Choose encryption";
        o.ProtectionChoice.Visibility = canChoose ? Visibility.Visible : Visibility.Collapsed;
        o.EncryptionDetails.Visibility = Connected || encrypted || choice == Protection.Encrypted
            ? Visibility.Visible : Visibility.Collapsed;
        o.KeyContinue.Visibility = !Connected && ready && encrypted ? Visibility.Visible : Visibility.Collapsed;
        o.ConnectionForm.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        o.ReviewProtection.Content = ready ? "Review encryption" : "Open encryption";
        o.ConnectionProtection.Text = !ready
            ? encrypted ? "Unlock your key and verify a separate backup before connecting." :
                "Choose encryption or explicitly continue without it before setting up a repository."
            : (Connected ? "" : "Step 3 of 3 • ") + (encrypted ? "Encrypted repository" :
                "No encryption • Repository readers can see filenames and contents.");
        o.VaultHint.Visibility = o.KeyForm.Visibility = Connected && !encrypted ? Visibility.Collapsed : Visibility.Visible;
        o.NewKey.IsEnabled = draft && templateKey == null;
        o.LoadKey.IsEnabled = draft || (saved?.EncryptionKey != null && !exists && identity == null);
        o.UnlockKey.IsEnabled = exists && identity == null;
        o.LockKey.IsEnabled = o.ExportKey.IsEnabled = identity != null;
        o.MigrationForm.Visibility = !Connected && ready ? Visibility.Visible : Visibility.Collapsed;
        o.KeyManagement.Visibility = identity == null ? Visibility.Collapsed : Visibility.Visible;
        o.PublicKey.Text = identity?.Recipient ?? "";
        o.DeviceKeys.IsReadOnly = saved != null;
        o.CheckBackup.IsEnabled = o.Reprotect.IsEnabled = !Running;
        o.BackupState.Text = identity != null && verifiedKey == identity.Recipient ? "Backup verified in this session." : "Check a separate backup before relying on recovery.";
        o.KeyState.Text = identity != null ? "Unlocked • " + identity.Recipient :
            KeyLocked ? "Locked • Enter your passphrase or import the matching backup." :
            saved == null ? "Create or import a key, then back it up and verify the backup." :
            "Readable repository • Use a new profile and an empty repository to enable encryption.";
    }

    private async Task VerifyKeyBackupAsync(string source, string password)
    {
        var key = identity!;
        await key.VerifyBackupAsync(source,password,lifetime.Token);
        if (identity != key) return;
        verifiedKey = key.Recipient;
        options.KeyMessage.Text = Connected ? "Recovery challenge passed." : "Backup verified. Continue to Connection.";
    }

    private async Task KeyAction(string action)
    {
        if (Busy) return;
        BeginMaintenance();
        var o = options;
        var generation = lockGeneration;
        var password = o.KeyPass.Password;
        var repeat = o.KeyRepeat.Password;
        o.KeyPass.Clear();
        o.KeyRepeat.Clear();
        o.KeyMessage.Text = "Checking key…";
        AgeIdentity? candidate = null;
        try
        {
            if (action == "protect")
            {
                if (password != repeat) throw new ArgumentException("Passphrases must match.");
                await identity!.ChangePasswordAsync(KeyPath,password,lifetime.Token);
                verifiedKey = null;
                o.KeyMessage.Text = "Passphrase updated. Make and verify a new backup. Older copies can still unlock this key.";
                return;
            }
            if (action == "export")
            {
                var save = new SaveFileDialog { Filter="Protected age key|*.age", FileName="GitDrive-backup.age" };
                if (save.ShowDialog(DialogOwner) != true) { o.KeyMessage.Text = ""; return; }
                CheckBackupLocation(save.FileName);
                File.Copy(KeyPath,save.FileName,false);
                o.KeyMessage.Text = "Protected key copied. Keep your passphrase separately.";
                return;
            }
            var source = KeyPath;
            if (action is "import" or "check")
            {
                var open = new OpenFileDialog { Filter="Protected age key|*.age" };
                if (open.ShowDialog(DialogOwner) != true) { o.KeyMessage.Text = ""; return; }
                source = open.FileName;
            }
            if (action == "check")
            {
                CheckBackupLocation(source);
                await VerifyKeyBackupAsync(source,password);
                return;
            }
            if (action == "create" && password != repeat) throw new ArgumentException("Passphrases must match.");
            candidate = action == "create" ? await AgeIdentity.CreateAsync(KeyPath,password,lifetime.Token)
                : await AgeIdentity.UnlockAsync(source,password,lifetime.Token);
            if (generation != lockGeneration || exiting) throw new IOException("Unlock again after signing in.");
            if ((saved?.EncryptionKey ?? templateKey) is string expected && candidate.Recipient != expected)
                throw new IOException("This key belongs to a different profile.");

            if (saved?.DeviceKeys is string devices)
            {
                o.DeviceKeys.Text = devices;
                await candidate.SetRecipientsAsync(devices.Split('\n'),lifetime.Token);
            }
            if (generation != lockGeneration || exiting) throw new IOException("Unlock again.");
            if (action == "import")
            {
                Directory.CreateDirectory(dataDirectory);
                SafeFileSystem.RejectReparsePoints(KeyPath);
                File.Copy(source,KeyPath,false);
            }
            choice = Protection.Encrypted;
            identity = candidate;
            idleLock.Start();
            candidate = null;
            o.KeyMessage.Text = "Keep a backup outside GitDrive. Enter its passphrase and select Verify backup.";
            ShowStatus(new(Connected ? "Encryption unlocked. Start or resume synchronization." : "Verify your key backup before connecting."));
        }
        catch (Exception ex) { o.KeyMessage.Text = ex.Message; }
        finally
        {
            candidate?.Dispose();
            EndMaintenance();
            if (o.KeyMessage.Text.Length > 0) o.EncryptionScroll.ScrollToTop();
        }
    }
}
