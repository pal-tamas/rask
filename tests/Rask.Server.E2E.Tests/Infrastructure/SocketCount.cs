using Microsoft.Playwright;

namespace Rask.Server.E2E.Tests.Infrastructure;

/// <summary>
///     The frames a page's live socket sent and received, counted from a mark a journey step sets: what a step put
///     on the wire, and nothing an earlier step did.
/// </summary>
/// <remarks>
///     Made before the page loads anything (a session's <c>beforeLoad</c>), so the counter is on the socket before
///     its hello is, and a hello said to have gone is already in the count.
/// </remarks>
internal sealed class SocketCount
{
    private readonly int[] _counts = new int[2];
    private SocketHello _hello;
    private (int Sent, int Received) _before;

    public SocketCount(IPage page)
    {
        page.WebSocket += (_, socket) =>
        {
            socket.FrameSent += (_, _) => Interlocked.Increment(ref _counts[0]);
            socket.FrameReceived += (_, _) => Interlocked.Increment(ref _counts[1]);
        };
        _hello = SocketHello.Watch(page);
    }

    /// <summary>Waits for the hooks and the socket's hello, and counts from there.</summary>
    public async Task SettledAsync(HookSession session)
    {
        await session.HooksLoadedAsync();
        await _hello.SentAsync();
        Mark();
    }

    /// <summary>Loads the page afresh, on a socket of its own, and counts from once it has settled.</summary>
    public async Task LoadAsync(HookSession session)
    {
        _hello = SocketHello.Watch(session.Page);
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await SettledAsync(session);
    }

    /// <summary>Counts from here.</summary>
    public void Mark() => _before = Counts();

    /// <summary>
    ///     Counts from once the socket has been quiet for a moment: what answers the step before, an acknowledgement
    ///     a beat behind its render, is not this step's.
    /// </summary>
    public async Task MarkWhenQuietAsync(IPage page)
    {
        (int Sent, int Received) seen;
        do
        {
            seen = Counts();
            await page.WaitForTimeoutAsync(300);
        }
        while (seen != Counts());

        _before = seen;
    }

    /// <summary>Frames sent and received since the count was last started.</summary>
    public (int Sent, int Received) Frames()
    {
        var now = Counts();
        return (now.Sent - _before.Sent, now.Received - _before.Received);
    }

    private (int Sent, int Received) Counts() => (Volatile.Read(ref _counts[0]), Volatile.Read(ref _counts[1]));
}
