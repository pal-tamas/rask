using System.IO.Pipelines;

namespace Rask.Pdf.Tests;

/// <summary>
///     The DevTools pipe's own failures, made on purpose: in a real print they happen only when Chromium goes away between a
///     command's turn to write and its write, so a print test meets them by chance.
/// </summary>
public sealed class DevToolsConnectionTests
{
    [Fact]
    public async Task A_command_that_cannot_be_written_throws_the_writes_failure_to_its_sender_and_waits_for_no_reply()
    {
        var toBrowser = new MemoryStream();
        await toBrowser.DisposeAsync();
        var fromBrowser = new Pipe();
        await using var connection = new DevToolsConnection(toBrowser, fromBrowser.Reader.AsStream(), static () => "");

        var sent = connection.Send("Browser.getVersion", cancellation: TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => sent);
        Assert.False(connection.IsClosed);
    }
}
