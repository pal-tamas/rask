using System.IO.Pipelines;
using System.Text;
using Rask.Server.Transport;

namespace Rask.Server.Tests.Live;

/// <summary>
///     The comment an event stream writes between renders, so every proxy in the path sees the connection alive. The
///     stream's own loop sends it every fifteen seconds; these send it by hand, so neither the open nor the ended stream
///     depends on how long a test runs.
/// </summary>
public sealed class SseHeartbeatTests
{
    [Fact]
    public async Task An_open_stream_writes_an_empty_comment_as_its_heartbeat()
    {
        var pipe = new Pipe();
        var stream = new SseTransport(pipe.Writer, generation: 1);

        await stream.HeartbeatAsync(TestContext.Current.CancellationToken);

        Assert.Equal(":\n\n", Written(pipe));
    }

    [Fact]
    public async Task An_ended_stream_writes_no_heartbeat()
    {
        var pipe = new Pipe();
        var stream = new SseTransport(pipe.Writer, generation: 1);
        stream.Abort();

        await stream.HeartbeatAsync(TestContext.Current.CancellationToken);

        Assert.Empty(Written(pipe));
    }

    // What has been flushed to the response so far, without waiting for more.
    private static string Written(Pipe pipe)
    {
        if (!pipe.Reader.TryRead(out var read))
        {
            return "";
        }

        var text = Encoding.UTF8.GetString(read.Buffer);
        pipe.Reader.AdvanceTo(read.Buffer.End);
        return text;
    }
}
