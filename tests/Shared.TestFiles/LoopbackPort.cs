using System.Net;
using System.Net.Sockets;

namespace Rask.TestFiles;

/// <summary>
///     Asks the OS for a free loopback port, so nothing in this suite has to keep a list of numbers unique
///     by hand.
/// </summary>
/// <remarks>
///     <para>
///         Every fixture used to declare a constant. That was unique <em>within</em> a run, which is all the
///         comments claimed, but each copy of the suite on the machine claimed the same numbers — so a
///         straggler host, or a second worktree mid-suite, produced either a bind failure or, worse, a poll
///         that succeeded against somebody else's process. <c>5099</c> was the sharpest case: the
///         browser gate ran on it, so one leftover host blocked that gate in every
///         worktree on the machine.
///     </para>
///     <para>
///         The probe binds the family <c>localhost</c> will actually resolve to. A <c>localhost</c> prefix
///         holds <c>[::1]</c> only where IPv6 is available (measured in #612 — which is also why a port can
///         look free on <c>127.0.0.1</c> and still refuse to bind), so probing the wrong family hands back a
///         number that is not free for the thing about to use it.
///     </para>
///     <para>
///         Releasing the probe before the real listener binds leaves a window in which someone else can take
///         the port. That is unavoidable here: an <see cref="System.Diagnostics.Process">out-of-process</see>
///         host has to be <em>told</em> where to listen, so the number must be decided before anything binds
///         — the "let <c>HttpListener.Start()</c> be the authoritative test" trick that fixed the in-process
///         static hosts does not transfer. Callers close the window by retrying: see
///         <see cref="LooksLikeAddressInUse" />.
///     </para>
/// </remarks>
internal static class LoopbackPort
{
    // Ports this process has handed out. The OS may give a just-released ephemeral port straight back (Linux
    // does, now and then), so two hosts asked for in a row could be told the same number.
    private static readonly HashSet<int> HandedOut = [];
    private static readonly Lock Gate = new();

    /// <summary>
    ///     Returns a port the OS has just confirmed free on every loopback family, for a host told <c>localhost</c>:
    ///     Kestrel binds both, and when one is taken it listens on the other alone, so a port another host holds on
    ///     <c>127.0.0.1</c> would put the browser on that host.
    /// </summary>
    public static int Reserve()
    {
        lock (Gate)
        {
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var port = Probe(Socket.OSSupportsIPv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback);
                if ((!Socket.OSSupportsIPv6 || Bindable(IPAddress.Loopback, port)) && HandedOut.Add(port))
                {
                    return port;
                }
            }

            throw new InvalidOperationException("The OS kept handing back ports this run already gave out, or that another host holds.");
        }
    }

    /// <summary>
    ///     Returns a port the OS has just confirmed free on <paramref name="loopback" />, for a host told an
    ///     explicit address (<c>127.0.0.1</c>) rather than <c>localhost</c>.
    /// </summary>
    public static int Reserve(IPAddress loopback)
    {
        lock (Gate)
        {
            for (var attempt = 0; attempt < 64; attempt++)
            {
                var port = Probe(loopback);
                if (HandedOut.Add(port))
                {
                    return port;
                }
            }

            throw new InvalidOperationException("The OS kept handing back ports this run already gave out.");
        }
    }

    private static bool Bindable(IPAddress loopback, int port)
    {
        var probe = new TcpListener(loopback, port);
        try
        {
            probe.Start();
            return true;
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

    private static int Probe(IPAddress loopback)
    {
        var probe = new TcpListener(loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    /// <summary>
    ///     True when a host's drained output is the "someone already has that port" failure rather than the
    ///     app being broken. Without this the two are indistinguishable: a child that fails to bind exits
    ///     immediately, and the fixture reported that as "exited before becoming ready", sending the reader
    ///     after a bug in the sample.
    /// </summary>
    /// <remarks>
    ///     Kestrel fails fast with <c>IOException: Failed to bind to address http://localhost:{port}:
    ///     address already in use.</c> Both fragments are matched: the second is the OS text and can be
    ///     localised, the first is Kestrel's own and is not.
    /// </remarks>
    public static bool LooksLikeAddressInUse(string log) =>
        log.Contains("address already in use", StringComparison.OrdinalIgnoreCase)
        || log.Contains("Failed to bind to address", StringComparison.OrdinalIgnoreCase)
        || log.Contains("Only one usage of each socket address", StringComparison.OrdinalIgnoreCase);
}
