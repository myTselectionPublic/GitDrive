using System;
using System.IO;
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
    private string KeyPath => Path.Combine(dataDirectory,"identity.age");
    private bool KeyLocked => identity == null && (saved?.EncryptionKey != null || templateKey != null || File.Exists(KeyPath));

    private string? RequireRecipient()
    {
        if (KeyLocked || identity?.Locked == true) throw new IOException("Unlock this profile under Options → Encryption.");
        if (saved != null) AgeIdentity.Require(saved,identity);
        return identity?.Recipient;
    }

    private void WireEncryption(bool live)
    {
        if (live) SystemEvents.SessionSwitch += SessionChanged;
        var o = options;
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
        if (Running && !Busy) await PauseAsync();
        UpdateEncryption();
        ShowStatus(new("Locked. Unlock and resume to synchronize."));
    }

    private void UpdateEncryption()
    {
        var o = options;
        var exists = File.Exists(KeyPath);
        var draft = saved == null && identity == null && !exists;
        o.NewKey.IsEnabled = draft && templateKey == null;
        o.LoadKey.IsEnabled = draft || (saved?.EncryptionKey != null && !exists && identity == null);
        o.UnlockKey.IsEnabled = exists && identity == null;
        o.LockKey.IsEnabled = o.ExportKey.IsEnabled = identity != null;
        o.KeyState.Text = identity != null ? "Unlocked • " + identity.Recipient :
            KeyLocked ? "Locked • Enter your passphrase or import the matching backup." :
            saved == null ? "Readable by default • Create or import a key before connecting." :
            "Readable repository • Use a new profile and an empty repository to enable encryption.";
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
            if (action == "export")
            {
                var save = new SaveFileDialog { Filter="Protected age key|*.age", FileName="GitDrive-backup.age" };
                if (save.ShowDialog(DialogOwner) != true) { o.KeyMessage.Text = ""; return; }
                var folder = Path.TrimEndingDirectorySeparator(ResolveFolder(o.FolderBox.Text.Trim())) + Path.DirectorySeparatorChar;
                if (save.FileName.StartsWith(folder,StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a location outside the sync folder.");
                File.Copy(KeyPath,save.FileName,false);
                o.KeyMessage.Text = "Protected key copied. Keep your passphrase separately.";
                return;
            }
            var source = KeyPath;
            if (action == "import")
            {
                var open = new OpenFileDialog { Filter="Protected age key|*.age" };
                if (open.ShowDialog(DialogOwner) != true) { o.KeyMessage.Text = ""; return; }
                source = open.FileName;
            }
            if (action == "create" && password != repeat) throw new ArgumentException("Passphrases must match.");
            candidate = action == "create" ? await AgeIdentity.CreateAsync(KeyPath,password,lifetime.Token)
                : await AgeIdentity.UnlockAsync(source,password,lifetime.Token);
            if (generation != lockGeneration || exiting) throw new IOException("Unlock again after signing in.");
            if ((saved?.EncryptionKey ?? templateKey) is string expected && candidate.Recipient != expected)
                throw new IOException("This key belongs to a different profile.");
            if (action == "import")
            {
                Directory.CreateDirectory(dataDirectory);
                File.Copy(source,KeyPath,false);
            }
            identity = candidate;
            candidate = null;
            o.KeyMessage.Text = "Back up the key outside GitDrive before syncing. Losing the key or passphrase prevents recovery.";
            ShowStatus(new("Encryption unlocked. Start or resume synchronization."));
        }
        catch (Exception ex) { o.KeyMessage.Text = ex.Message; }
        finally { candidate?.Dispose(); EndMaintenance(); }
    }
}
