using System.Net;
using System.Net.Sockets;

namespace Rask.Testing;

/// <summary>A free loopback port, asked of the OS, for an app that has to be told where to listen.</summary>
/// <remarks>
///     The number is asked of the family <c>localhost</c> resolves to first (IPv6 where the machine has it), and kept
///     only when it is free on EVERY loopback family: Kestrel binds <c>localhost</c> on both, and when one of them is
///     taken it warns and listens on the other alone. A port free on <c>[::1]</c> but held on <c>127.0.0.1</c> by
///     another host then starts the app on half of <c>localhost</c>, and the browser and the health poll reach the
///     other host on the rest — a sign-out answered 405, a page that is not there answered whole, then nothing once
///     that host stopped. The probe is released before the host binds, which leaves a window another
///     process can take the port in: an out-of-process host has to be told its port before it listens. The caller
///     closes it by starting again on a new port when the host says the address was in use
///     (<see cref="LooksLikeAddressInUse" />).
/// </remarks>
internal static class LoopbackPort
{
    // The OS may hand a just-released port straight back, so two sites asked for in a row could get one number.
    private static readonly HashSet<int> HandedOut = [];
    private static readonly Lock Gate = new();

    /// <summary>A port the OS has just confirmed free, and not handed to another site in this process.</summary>
    public static int Reserve() => Reserve(Probe);

    /// <summary>The first of <paramref name="candidates" /> free on every loopback family and not handed out before.</summary>
    /// <param name="candidates">Where the numbers come from: the OS's free port, or a test's.</param>
    /// <returns>The port.</returns>
    internal static int Reserve(Func<int> candidates)
    {
        lock (Gate)
        {
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var port = candidates();
                if (FreeOnEveryLoopback(port) && HandedOut.Add(port))
                {
                    return port;
                }
            }

            throw new InvalidOperationException(
                "The OS kept handing back ports this test run already gave out, or that another host holds.");
        }
    }

    /// <summary>Whether <paramref name="port" /> can be bound on <c>127.0.0.1</c>, and on <c>[::1]</c> where there is IPv6.</summary>
    /// <param name="port">The port.</param>
    /// <returns>Whether every loopback family has it free.</returns>
    internal static bool FreeOnEveryLoopback(int port)
    {
        IPAddress[] loopbacks = Socket.OSSupportsIPv6 ? [IPAddress.Loopback, IPAddress.IPv6Loopback] : [IPAddress.Loopback];
        foreach (var loopback in loopbacks)
        {
            var probe = new TcpListener(loopback, port);
            try
            {
                probe.Start();
            }
            catch (SocketException)
            {
                return false;
            }
            finally
            {
                probe.Stop();
            }
        }

        return true;
    }

    /// <summary>Whether a host's output is Kestrel's "the port is taken" rather than the app failing.</summary>
    public static bool LooksLikeAddressInUse(string output) =>
        output.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
        || output.Contains("Failed to bind to address", StringComparison.OrdinalIgnoreCase)
        || output.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase);

    private static int Probe()
    {
        var loopback = Socket.OSSupportsIPv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback;
        var probe = new TcpListener(loopback, 0);
        probe.Start();
        try
        {
            return ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        finally
        {
            probe.Stop();
        }
    }
}
