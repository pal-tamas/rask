using System.Diagnostics;
using System.Security.Claims;
using Rask.Server.DataMode;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Transport;

namespace Rask.Server.Tests.DataMode;

/// <summary>
///     A data channel's sends against a page that has stopped reading: <c>SendTimeout</c> bounds each one, the
///     connection is aborted, and the channel is not wedged.
/// </summary>
public sealed class DataSessionTests
{
    private static DataSession NewSession() => new("s", new ClaimsPrincipal(new ClaimsIdentity()), null);

    [Fact]
    public async Task A_send_to_a_page_that_stopped_reading_is_abandoned_at_SendTimeout_and_the_connection_aborted()
    {
        using var session = NewSession();
        var socket = new StallingWebSocket();
        var transport = new WebSocketTransport(socket);
        session.Attach(transport, DataFrames.DefaultPieceChars);

        var started = Stopwatch.GetTimestamp();
        await session.SendAsync("{}"u8.ToArray(), TimeSpan.FromMilliseconds(200), CancellationToken.None);

        Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(10), "the send must not have waited out the test");
        Assert.Equal(1, socket.Aborted);
        Assert.Equal(("send timeout", ClosedBy.Timeout), (transport.Record.Reason, transport.Record.By));
    }

    [Fact]
    public async Task After_a_send_timed_out_the_channel_sends_on_its_next_connection()
    {
        using var session = NewSession();
        session.Attach(new WebSocketTransport(new StallingWebSocket()), DataFrames.DefaultPieceChars);
        await session.SendAsync("{}"u8.ToArray(), TimeSpan.FromMilliseconds(100), CancellationToken.None);
        var next = new StallingWebSocket();
        next.Release();

        session.Attach(new WebSocketTransport(next), DataFrames.DefaultPieceChars);
        await session.SendAsync("{}"u8.ToArray(), TimeSpan.FromSeconds(5), CancellationToken.None);

        await next.Delivered.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
        Assert.Equal(0, next.Aborted);
    }

    [Fact]
    public async Task An_answer_finishing_as_the_page_reconnects_goes_out_after_the_ready_never_before_it()
    {
        using var session = NewSession();
        var socket = new StallingWebSocket();
        var attaching = session.AttachAsync(
            new WebSocketTransport(socket), DataFrames.DefaultPieceChars, "ready"u8.ToArray(), TimeSpan.FromSeconds(5), CancellationToken.None);
        await socket.Sending.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        var answering = session.SendAsync("reply"u8.ToArray(), TimeSpan.FromSeconds(5), CancellationToken.None);
        socket.Release();
        await attaching;
        await answering;

        Assert.Equal(["ready", "reply"], socket.Frames);
    }

    [Fact]
    public async Task A_send_with_no_connection_attached_is_dropped_without_waiting()
    {
        using var session = NewSession();

        var sending = session.SendAsync("{}"u8.ToArray(), TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.True(sending.IsCompleted);
        await sending;
    }

    [Theory]
    [InlineData(0, 100, true)]
    [InlineData(3, 3, true)]
    [InlineData(3, 4, false)]
    public void A_batch_is_admitted_while_the_seconds_frames_stay_within_the_cap(int max, int frames, bool admitted)
    {
        using var session = NewSession();

        var fits = session.TryAdmit(frames, max);

        Assert.Equal(admitted, fits);
    }

    [Fact]
    public void Batches_in_the_same_second_add_up()
    {
        using var session = NewSession();
        Assert.True(session.TryAdmit(2, 3));

        var second = session.TryAdmit(2, 3);

        Assert.False(second);
    }
}
