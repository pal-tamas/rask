using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Live;

using static Rask.Markup;

/// <summary>
///     A page under test takes its turn and its lock in one order: a render asked for by code that has the turn, while the
///     test renders on another thread, waits for neither.
/// </summary>
public sealed class RenderedTurnTests
{
    [Fact]
    public void A_render_asked_for_in_the_pages_turn_while_the_test_renders_keeps_neither_waiting()
    {
        List<RaskDiagnosticEvent> said = [];
        using var capture = RaskDiagnostics.Capture(e =>
        {
            lock (said)
            {
                said.Add(e);
            }
        });
        var page = Rendered.Render(() => P["page"]);
        var handle = (IRenderHandle)page;
        var renders = new Thread(() => page.Render());

        using (PageTurn.Take(handle.Turn, by: null, "a form's check"))
        {
            renders.Start();
            SpinWait.SpinUntil(() => renders.ThreadState.HasFlag(ThreadState.WaitSleepJoin));
            _ = handle.RequestRender();
        }

        renders.Join();
        Assert.DoesNotContain(said, static e => e.Message.Contains("without awaiting", StringComparison.Ordinal));
    }
}
