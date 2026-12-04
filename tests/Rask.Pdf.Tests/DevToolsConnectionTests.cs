using System.IO.Pipelines;

namespace Rask.Pdf.Tests;

/// <summary>
///     The DevTools pipe's own failures, without a browser: a command the pipe cannot take fails with the pipe's error,
///     at once — never left waiting for a reply that cannot come.
/// </summary>
public sealed class DevToolsConnectionTests
{
    [Fact]
    public async Task A_command_the_pipe_refuses_fails_with_the_pipes_error_and_waits_for_no_reply()
    {
        var silent = new Pipe();
        await using var connection = new DevToolsConnection(
            new MemoryStream([], writable: false), silent.Reader.AsStream(), static () => "");

        var refused = await Record.ExceptionAsync(() =>
            connection.Send("Browser.getVersion").WaitAsync(TestContext.Current.CancellationToken));

        Assert.IsType<NotSupportedException>(refused);
        Assert.False(connection.IsClosed);
    }
}
