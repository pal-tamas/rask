using Rask.Server.Transport;

namespace Rask.Server.Forms;

/// <summary>A session's connection while a posted form runs in it: open, so that the page is drawn between two events as on a live page, and read by nobody.</summary>
internal sealed class NobodyConnected : ILiveTransport
{
    public bool IsOpen => true;

    public ConnectionRecord Record { get; } = new(0, "form post", 0);

    public ValueTask SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct) => ValueTask.CompletedTask;

    public Task CloseAsync(LiveTransportClose reason, string description, CancellationToken ct) => Task.CompletedTask;

    public void Abort()
    {
        // Nothing to drop.
    }
}
