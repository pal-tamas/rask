#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Collections.Concurrent;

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
        var rendered = Rendered.Render(page);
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
        var rendered = Rendered.Render(page);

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
        var rendered = Rendered.Render(page);

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.ShipAll.Send());

        rendered.Shows("error:no stock");
        page.ShipAll.Reset();
        rendered.DoesNotShow("error:");
    }

    [Fact]
    public async Task A_command_with_an_answer_keeps_it()
    {
        var page = new Shipping();
        Rendered.Render(page);
        page.Finish();

        var label = await page.Label.Send(7);

        Assert.Equal("label-7", label);
        Assert.Equal("label-7", page.Label.Data);
    }

    [Fact]
    public async Task A_command_is_a_click_handler()
    {
        var page = new Shipping();
        var rendered = Rendered.Render(page);
        page.Finish();

        await rendered.Click("Ship all");

        Assert.False(page.ShipAll.IsPending);
    }

    [Fact]
    public void A_command_with_an_answer_shows_none_before_its_first_send()
    {
        var printer = new Printer();

        var rendered = Rendered.Render(printer);

        rendered.Shows("idle 7:ready error:none label:none");
    }

    [Fact]
    public async Task Two_sends_for_one_row_keep_it_pending_until_both_end()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var first = printer.Print.Send(7);
        _ = printer.Print.Send(7);

        printer.Finish("label-a");
        await first;

        rendered.Shows("printing 7:pending error:none label:label-a");
    }

    [Fact]
    public async Task A_failed_send_keeps_its_error_beside_the_last_answer_until_reset_clears_both()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var printed = printer.Print.Send(1);
        printer.Finish("label-1");
        await printed;
        var failing = printer.Print.Send(2);
        printer.Fail("jammed");
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing);
        rendered.Shows("idle 7:ready error:jammed label:label-1");

        printer.Print.Reset();

        rendered.Shows("idle 7:ready error:none label:none");
    }

    [Fact]
    public async Task A_command_called_off_has_not_failed_and_is_free_again()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var printed = printer.Print.Send(1);

        printer.CallOff();
        await Assert.ThrowsAsync<OperationCanceledException>(() => printed);

        rendered.Shows("idle 7:ready error:none label:none");
    }

    private sealed partial class Printer : Component
    {
        private readonly ConcurrentQueue<TaskCompletionSource<string>> _jobs = new();

        public Command<int, string> Print => Command((int id) =>
        {
            var job = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _jobs.Enqueue(job);
            return job.Task;
        });

        public void Finish(string label) => Next().SetResult(label);

        public void CallOff() => Next().SetException(new OperationCanceledException());

        public void Fail(string why) => Next().SetException(new InvalidOperationException(why));

        protected override Component? Render() =>
            P[$"{(Print.IsPending ? "printing" : "idle")} 7:{(Print.IsPendingFor(7) ? "pending" : "ready")} "
              + $"error:{Print.Error?.Message ?? "none"} label:{Print.Data ?? "none"}"];

        private TaskCompletionSource<string> Next() =>
            _jobs.TryDequeue(out var job) ? job : throw new InvalidOperationException("Nothing is printing.");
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
