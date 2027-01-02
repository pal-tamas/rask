using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Shutdown;

#pragma warning disable RASK019 // test-infra apps predate framework-managed <head>

namespace Rask.Server.Tests.Infrastructure;

// A click that runs uninterruptible work, for the shutdown tests: the handler counts itself in the calls the test
// hands its host — as the interceptor around an [Uninterruptible] method counts in the process's — and waits at the
// gate. Its own app, so no other class's gate is reassigned under it.
public sealed partial class UninterruptibleGateApp : Component
{
    public static TaskCompletionSource Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Set when the handler has counted itself in and reached the gate.
    public static TaskCompletionSource Parked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal static UninterruptibleCalls Calls = new(TimeProvider.System);

    public int Counter;

    protected override Component? HeadAssets => Markup.Title["uninterruptible"];
    protected override string? HtmlLang => null;

    protected override Component? Render() =>
    [
        Markup.P[$"count={Counter}"],
        Button
            .OnClick(async () =>
        {
            using var call = Calls.Enter("PrinterWork.Reset");
            Parked.TrySetResult();
            await Gate.Task;
            Counter++;
        })["restart"]
    ];
}
