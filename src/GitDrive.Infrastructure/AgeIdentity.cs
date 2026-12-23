using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed class AgeIdentity : IDisposable
{
    private byte[]? secret;
    public string Recipient { get; }
    private string[]? recipients;
    public string[] Recipients => recipients?.ToArray() ?? [Recipient];

    public async Task SetRecipientsAsync(IEnumerable<string> additional, CancellationToken token)
    {
        if (Locked) throw new IOException("Unlock first.");
        var keys = additional.Select(k=>k.Trim()).Where(k=>k.Length>0).Append(Recipient)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (keys.Length > 32 || keys.Any(k=>k.Length!=62 || !k.StartsWith("age1",StringComparison.Ordinal)))
            throw new ArgumentException("Enter up to 32 age public keys, one per line.");
        await Run(new { Action="validate", Recipients=keys }, _=>Task.CompletedTask, Stream.Null, token);
        recipients = keys;
    }

    public async Task VerifyBackupAsync(string backup, string password, CancellationToken token)
    {
        using var copy = await UnlockAsync(backup,password,token);
        if (copy.Recipient != Recipient) throw new InvalidDataException("The selected backup belongs to a different key.");
        var challenge = RandomNumberGenerator.GetBytes(32);
        using var cipher = new MemoryStream();
        await Seal(s=>s.WriteAsync(challenge,token).AsTask(),cipher,[Recipient],token);
        cipher.Position=0;
        using var restored = new MemoryStream();
        await copy.Open(s=>cipher.CopyToAsync(s,token),restored,token);
        if (!CryptographicOperations.FixedTimeEquals(challenge,restored.ToArray())) throw new InvalidDataException("Recovery check failed.");
    }

    public async Task ChangePasswordAsync(string path,string password,CancellationToken token)
    {
        using var verified = await WriteAsync(path,password,this,true,token);
    }

    public bool Locked => secret == null;
    private AgeIdentity(string[] fields)
    {
        secret = System.Text.Encoding.ASCII.GetBytes(fields[0]);
        Recipient = fields[1];
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref secret, null) is { } bytes) CryptographicOperations.ZeroMemory(bytes);
    }
    private string Key => System.Text.Encoding.ASCII.GetString(secret ?? throw new IOException("Unlock this profile first."));
    public static AgeIdentity? Require(SyncProfile profile, AgeIdentity? identity)
    {
        if (profile.EncryptionKey == null && identity == null && profile.DeviceKeys == null) return null;
        if (identity == null || identity.Locked || identity.Recipient != profile.EncryptionKey)
            throw new IOException("Unlock the matching encryption key first.");
        var otherKeys = string.Join("\n",identity.Recipients.Where(k=>k!=identity.Recipient));
        if (otherKeys != (profile.DeviceKeys ?? "")) throw new IOException("Authorized devices do not match this profile.");
        return identity;
    }

    private static async Task Run(object request, Func<Stream,Task> feed, Stream destination, CancellationToken token)
    {
        var path = Path.Combine(AppContext.BaseDirectory, NativeTools.HasBundle() ? "tools" : "", "gitdrive-age.exe");
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path)) throw new IOException("Missing age tool. Reinstall the complete GitDrive package.");
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = AppContext.BaseDirectory
        };
        start.Environment.Remove("GOTRACEBACK");
        using var child = Process.Start(start) ?? throw new IOException("Cannot run age.");
        void Stop() { try { if (!child.HasExited) child.Kill(true); } catch (InvalidOperationException) { } }
        using var cancel = token.Register(Stop);
        async Task Input()
        {
            try
            {
                await using var stdin = child.StandardInput.BaseStream;
                var header = JsonSerializer.SerializeToUtf8Bytes(request);
                try { await stdin.WriteAsync(header, token); }
                finally { CryptographicOperations.ZeroMemory(header); }
                await stdin.WriteAsync(new byte[]{10}, token);
                await feed(stdin);
            }
            catch { Stop(); throw; }
        }
        async Task Output()
        {
            try { await child.StandardOutput.BaseStream.CopyToAsync(destination, token); }
            catch { Stop(); throw; }
        }
        try
        {
            await Task.WhenAll(Input(), Output(), child.StandardError.BaseStream.CopyToAsync(Stream.Null, token), child.WaitForExitAsync(token));
            if (child.ExitCode != 0) throw new InvalidDataException("Age verification failed. Check your password, key and repository integrity.");
        }
        finally { Stop(); token.ThrowIfCancellationRequested(); }
    }

    internal Task Seal(Func<Stream,Task> input, Stream output, string[] recipients, CancellationToken token)
    {
        if (Locked || !recipients.Contains(Recipient)) throw new IOException("Missing local recipient.");
        return Run(new { Action="encrypt", Recipients=recipients }, input, output, token);
    }
    internal Task Open(Func<Stream,Task> input, Stream output, CancellationToken token) =>
        Run(new { Action="decrypt", Identity=Key }, input, output, token);

    public static async Task<AgeIdentity> UnlockAsync(string path, string password, CancellationToken token)
    {
        SafeFileSystem.RejectReparsePoints(path);
        if (new FileInfo(path).Length > 16384) throw new InvalidDataException("Unexpected key file.");
        using var output = new MemoryStream();
        try
        {
            await using var input = File.OpenRead(path);
            await Run(new { Action="unlock", Password=password }, s => input.CopyToAsync(s, token), output, token);
            return new(JsonSerializer.Deserialize<string[]>(output.GetBuffer().AsSpan(0,(int)output.Length))!);
        }
        finally { CryptographicOperations.ZeroMemory(output.GetBuffer()); }
    }
    public static async Task<AgeIdentity> CreateAsync(string path, string password, CancellationToken token)
        => await WriteAsync(path, password, null, false, token);

    private static async Task<AgeIdentity> WriteAsync(string path, string password, AgeIdentity? current, bool replace, CancellationToken token)
    {
        if (password.Length < 12 || password.Length > 512 || password.Trim().Length < 12)
            throw new ArgumentException("Enter a passphrase of 12 to 512 characters.");
        SafeFileSystem.RejectReparsePoints(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await Run(new { Action=current==null ? "new" : "protect", Password=password, Identity=current?.Key },
                    _ => Task.CompletedTask, file, token);
                file.Flush(true);
            }
            var verified = await UnlockAsync(temp, password, token);
            try
            {
                if (current != null && verified.Recipient != current.Recipient) throw new IOException("Key verification failed.");
                token.ThrowIfCancellationRequested();
                if (current?.Locked == true) throw new IOException("Unlock first.");
                File.Move(temp, path, replace);
                return verified;
            }
            catch { verified.Dispose(); throw; }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
