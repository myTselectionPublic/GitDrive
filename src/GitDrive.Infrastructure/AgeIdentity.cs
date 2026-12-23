using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed class AgeIdentity : IDisposable
{
    private byte[]? secret;
    public string Recipient { get; }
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
        if (profile.EncryptionKey == null && identity == null) return null;
        if (identity == null || identity.Locked || identity.Recipient != profile.EncryptionKey)
            throw new IOException("Unlock the matching encryption key first.");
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
                File.Move(temp, path, replace);
                return verified;
            }
            catch { verified.Dispose(); throw; }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
