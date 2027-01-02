using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     What a render that gave up names: the work still running when it is asked, or — all of it having finished in
///     the moment since — what it gave up on. Each is built finished or not by the test, never by waiting.
/// </summary>
public sealed class StalledWorkTests
{
    [Fact]
    public void Work_still_running_is_named_and_what_finished_since_is_not()
    {
        var still = new TaskCompletionSource();
        var stalled = new StalledWork(
            [
                new QuiescenceScope.Pending(Task.CompletedTask, null, new Rows(), PendingKind.Read),
                new QuiescenceScope.Pending(still.Task, null, new Report(), PendingKind.Hook),
            ],
            waveCapReached: false);

        var described = stalled.Describe();

        Assert.Equal(["Report (OnMount or OnUpdated)"], described);
    }

    [Fact]
    public void Work_that_all_finished_since_the_render_gave_up_is_named_as_it_was_given_up_on()
    {
        var stalled = new StalledWork(
            [
                new QuiescenceScope.Pending(Task.CompletedTask, null, new Rows(), PendingKind.Read),
                new QuiescenceScope.Pending(Task.CompletedTask, null, new Report(), PendingKind.Hook),
            ],
            waveCapReached: true);

        var described = stalled.Describe();

        Assert.Equal(["Rows (a Query read)", "Report (OnMount or OnUpdated)"], described);
        Assert.True(stalled.WaveCapReached);
    }

    private sealed class Rows : Component
    {
        protected override Component? Render() => Span;
    }

    private sealed class Report : Component
    {
        protected override Component? Render() => Span;
    }
}
