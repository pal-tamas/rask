using System.Net;
using System.Net.Sockets;

namespace Rask.Testing.Playwright.Tests;

/// <summary>
///     The port a site starts its app on is free on every loopback family. Kestrel binds <c>localhost</c> on both and, when
///     one is taken, listens on the other alone — so a port another host holds on <c>127.0.0.1</c> started the app on
///     <c>[::1]</c> only, and the browser reached the other host: a sign-out answered 405, then nothing once it stopped.
/// </summary>
public sealed class LoopbackPortTests
{
    [Fact]
    public void A_port_another_host_holds_on_IPv4_loopback_is_not_handed_out()
    {
        using var other = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        other.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        other.Listen();
        var held = ((IPEndPoint)other.LocalEndPoint!).Port;
        var asked = new Queue<int>([held, held]);

        var port = LoopbackPort.Reserve(() => asked.Count > 0 ? asked.Dequeue() : Free());

        Assert.NotEqual(held, port);
        Assert.False(LoopbackPort.FreeOnEveryLoopback(held));
        Assert.True(LoopbackPort.FreeOnEveryLoopback(port));
    }

    [Fact]
    public void A_port_another_host_holds_on_IPv6_loopback_alone_is_not_free()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "This machine has no IPv6 loopback.");
        using var other = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = false };
        other.Bind(new IPEndPoint(IPAddress.IPv6Loopback, 0));
        other.Listen();

        var free = LoopbackPort.FreeOnEveryLoopback(((IPEndPoint)other.LocalEndPoint!).Port);

        Assert.False(free);
    }

    private static int Free()
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.LocalEndPoint!).Port;
    }
}
