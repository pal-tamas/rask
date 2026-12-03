using Rask.Core.Browser;
using Rask.Core.Components;
using Rask.Core.Live;
using Rask.Core.Tests.Interop;

namespace Rask.Core.Tests.Browser;

// A browser push arrives through a static [JSInvokable] that cannot tell which session called it. On the
// Server host one process serves every session, so a watch id posted from another socket must not feed
// someone else's handler.
public class BrowserCallbackOwnershipTests
{
    [Fact]
    public void A_watch_answers_only_the_session_that_registered_it()
    {
        var mine = new TestJSRuntime();
        var watches = new JsCallbacks<Func<string, Task>>();
        var id = watches.Register(mine, _ => Task.CompletedTask);

        bool fromAnotherSession;
        using (JsCaller.Enter(new TestJSRuntime()))
        {
            fromAnotherSession = watches.TryGet(id, out _);
        }

        bool fromMine;
        using (JsCaller.Enter(mine))
        {
            fromMine = watches.TryGet(id, out _);
        }

        watches.Unregister(id);
        Assert.False(fromAnotherSession);
        Assert.True(fromMine);
    }

    [Fact]
    public async Task A_one_shot_gesture_result_survives_a_post_from_another_session()
    {
        var calls = 0;
        var id = GestureResultInterop.Register(_ =>
        {
            calls++;
            return Task.CompletedTask;
        });

        using (JsCaller.Enter(new TestJSRuntime()))
        {
            await GestureResultInterop.Result(id, "accepted");
        }

        var fromAnotherSession = calls;
        await GestureResultInterop.Result(id, "accepted");
        await GestureResultInterop.Result(id, "accepted");

        Assert.Equal(0, fromAnotherSession);
        Assert.Equal(1, calls);
    }
}
