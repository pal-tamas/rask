#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
namespace Rask.Core.Tests.Querying;

/// <summary>
///     A component's <c>Command(…)</c> member: pending while it runs — per argument for one that takes one — its error
///     and its answer kept for the screen until it runs again or is reset.
/// </summary>
public sealed class CommandTests
{
    [Fact]
    public async Task A_command_is_pending_while_it_runs_and_not_after()
    {
        var page = new Shipping();
        var rendered = Page.Render(page);
        rendered.Shows("idle");

        var sent = page.ShipAll.Send();
        rendered.Shows("shipping");
        page.Finish();
        await sent;

        rendered.Shows("idle");
    }

    [Fact]
    public async Task One_rows_command_is_pending_for_that_row_alone()
    {
        var page = new Shipping();
        var rendered = Page.Render(page);

        var sent = page.Ship.Send(7);
        rendered.Shows("7:pending 8:ready");
        page.Finish();
        await sent;

        rendered.Shows("7:ready 8:ready");
    }

    [Fact]
    public async Task A_command_that_fails_keeps_its_error_until_reset()
    {
        var page = new Shipping { Refuse = true };
        var rendered = Page.Render(page);

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.ShipAll.Send());

        rendered.Shows("error:no stock");
        page.ShipAll.Reset();
        rendered.DoesNotShow("error:");
    }

    [Fact]
    public async Task A_command_with_an_answer_keeps_it()
    {
        var page = new Shipping();
        Page.Render(page);
        page.Finish();

        var label = await page.Label.Send(7);

        Assert.Equal("label-7", label);
        Assert.Equal("label-7", page.Label.Data);
    }

    [Fact]
    public async Task A_command_is_a_click_handler()
    {
        var page = new Shipping();
        var rendered = Page.Render(page);
        page.Finish();

        await rendered.Click("Ship all");

        Assert.False(page.ShipAll.IsPending);
    }

    private sealed partial class Shipping : Component
    {
        private TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Refuse { get; init; }

        public Command ShipAll => Command(async () =>
        {
            if (Refuse)
            {
                throw new InvalidOperationException("no stock");
            }

            await _done.Task;
        });

        public Command<int> Ship => Command(async (int id) => await _done.Task);

        public Command<int, string> Label => Command(async (int id) =>
        {
            await _done.Task;
            return $"label-{id}";
        });

        public void Finish() => _done.TrySetResult();

        protected override Component? Render() =>
            Div[
                P[ShipAll.IsPending ? "shipping" : "idle"],
                P[ShipAll.Error is { } error ? "error:" + error.Message : null],
                P[$"7:{(Ship.IsPendingFor(7) ? "pending" : "ready")} 8:{(Ship.IsPendingFor(8) ? "pending" : "ready")}"],
                Button.OnClick(ShipAll)["Ship all"],
                Button.OnClick(() => Ship.Send(7))["Ship 7"]
            ];
    }
}
