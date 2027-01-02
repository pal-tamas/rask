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

    // In a print it is met only when Chromium goes away between a command and its reply.
    [Fact]
    public async Task A_command_whose_reply_never_comes_is_told_that_the_pipe_closed_and_so_is_the_next()
    {
        await using var toBrowser = new MemoryStream();
        var fromBrowser = new Pipe();
        await using var connection = new DevToolsConnection(toBrowser, fromBrowser.Reader.AsStream(), static () => " Its last words.");
        var waiting = connection.Send("Page.printToPDF", cancellation: TestContext.Current.CancellationToken);

        await fromBrowser.Writer.CompleteAsync();
        var refused = await Assert.ThrowsAsync<IOException>(() => waiting);
        var next = await Assert.ThrowsAsync<IOException>(() => connection.Send("Browser.getVersion", cancellation: TestContext.Current.CancellationToken));

        Assert.True(connection.IsClosed);
        Assert.Equal("Chromium closed its DevTools pipe: it exited or crashed. Its last words.", refused.Message);
        Assert.Equal(refused.Message, next.Message);
    }
}
