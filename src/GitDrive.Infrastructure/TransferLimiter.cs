using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using GitDrive.Application;

namespace GitDrive.Infrastructure;

// Per Git invocation. Forward opaque HTTPS traffic only to the configured endpoint.
// Git retains TLS, certificate validation and all repository authentication.
internal sealed class TransferLimiter : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Uri target;
    private readonly Pacer upload;
    private readonly Pacer download;
    private readonly Task loop;
    internal string Address => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";

    internal TransferLimiter(Uri target, RunRules rules)
    {
        if (target.Scheme != "https" || target.UserInfo != "") throw new ArgumentException("Expected an HTTPS remote.");
        this.target = target;
        upload = new(rules.UploadKiB);
        download = new(rules.DownloadKiB);
        listener.Start(8);
        loop = ServeAsync(stop.Token);
    }

    private async Task ServeAsync(CancellationToken token)
    {
        var active = new List<Task>();
        try
        {
            while (!token.IsCancellationRequested)
            {
                active.RemoveAll(t => t.IsCompleted);
                if (active.Count >= 8) { await Task.WhenAny(active); continue; }
                var connection = await listener.AcceptTcpClientAsync(token);
                active.Add(TunnelAsync(connection, token));
            }
        }
        catch (Exception ex) when (token.IsCancellationRequested && ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
        finally { await Task.WhenAll(active); }
    }

    private async Task TunnelAsync(TcpClient client, CancellationToken token)
    {
        using var owned = client;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var ct = lifetime.Token;
        try
        {
            lifetime.CancelAfter(TimeSpan.FromSeconds(15));
            var local = client.GetStream();
            var header = new byte[8192];
            var count = 0;
            while (count < header.Length)
            {
                var read = await local.ReadAsync(header.AsMemory(count), ct);
                if (read == 0) return;
                count += read;
                if (header.AsSpan(0, count).EndsWith("\r\n\r\n"u8)) break;
            }
            var text = Encoding.ASCII.GetString(header, 0, count);
            var expected = $"CONNECT {target.Host}:{target.Port} HTTP/1.";
            if (!text.EndsWith("\r\n\r\n", StringComparison.Ordinal) ||
                !text.StartsWith(expected, StringComparison.OrdinalIgnoreCase)) return;
            using var server = new TcpClient();
            await server.ConnectAsync(target.IdnHost, target.Port, ct);
            await local.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray(), ct);
            lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
            var remote = server.GetStream();
            var send = upload.CopyAsync(local, remote, ct);
            var receive = download.CopyAsync(remote, local, ct);
            await Task.WhenAny(send, receive);
            await lifetime.CancelAsync();
            await Task.WhenAll(send, receive);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        await loop;
        stop.Dispose();
    }

    internal sealed class Pacer(int kib)
    {
        private readonly object gate = new();
        private long until;

        internal async Task CopyAsync(Stream source, Stream destination, CancellationToken token)
        {
            var buffer = new byte[kib == 0 ? 65536 : Math.Clamp(kib * 64, 256, 65536)];
            while (await source.ReadAsync(buffer, token) is var count && count != 0)
            {
                if (kib > 0)
                {
                    long due;
                    lock (gate)
                    {
                        due = Math.Max(until, Stopwatch.GetTimestamp());
                        until = due + (long)Math.Ceiling(count * (double)Stopwatch.Frequency / (1024d * kib));
                    }
                    var delay = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), due);
                    if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
                }
                await destination.WriteAsync(buffer.AsMemory(0, count), token);
            }
        }
    }
}
