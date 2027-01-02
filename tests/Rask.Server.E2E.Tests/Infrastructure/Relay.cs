using System.Net;
using System.Net.Sockets;

namespace Rask.Server.E2E.Tests.Infrastructure;

/// <summary>
///     The one address a browser knows, in front of whichever host is <see cref="Behind" /> it: a deploy starts the next host
///     and points the address at it. Bytes are carried as they come, so a socket is the host's own, and closes as it does.
/// </summary>
internal sealed class Relay : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private volatile Uri _behind;

    public Relay(string behind)
    {
        _behind = new Uri(behind);
        _listener.Start();
        Address = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _accepting = AcceptAsync();
    }

    /// <summary>The address, which never moves.</summary>
    public string Address { get; }

    /// <summary>The host that new connections reach; those open already stay with theirs.</summary>
    public void Behind(string host) => _behind = new Uri(host);

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                _ = CarryAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
            }
        }
        catch (OperationCanceledException)
        {
            // The test is over.
        }
    }

    private async Task CarryAsync(TcpClient browser)
    {
        using (browser)
        using (var host = new TcpClient())
        {
            try
            {
                await host.ConnectAsync(IPAddress.Loopback, _behind.Port, _stop.Token);
                var (from, to) = (browser.GetStream(), host.GetStream());
                await Task.WhenAny(from.CopyToAsync(to, _stop.Token), to.CopyToAsync(from, _stop.Token));
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
            {
                // Nobody behind the address, or one side went: the browser sees its connection close.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _accepting;
        _listener.Dispose();
        _stop.Dispose();
    }
}
