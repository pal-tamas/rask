#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Collections.Concurrent;

namespace Rask.Core.Tests.Querying;

/// <summary>
///     A component's <c>Command(…)</c> member: running once at a time for each argument, and how its last run stands kept for
///     the screen until it runs again or is reset.
/// </summary>
public sealed class CommandTests
{
    [Fact]
    public async Task A_command_is_running_while_it_runs_and_not_after()
    {
        var page = new Shipping();
        var rendered = Rendered.Render(page);
        rendered.Shows("idle");

        var sent = page.ShipAll.Run();
        rendered.Shows("shipping");
        page.Finish();
        await sent;

        rendered.Shows("idle");
    }

    [Fact]
    public async Task One_rows_command_is_running_for_that_row_alone()
    {
        var page = new Shipping();
        var rendered = Rendered.Render(page);

        var sent = page.Ship.Run(7);
        rendered.Shows("7:pending 8:ready");
        page.Finish();
        await sent;

        rendered.Shows("7:ready 8:ready");
    }

    [Fact]
    public async Task A_command_that_faults_keeps_its_error_until_reset()
    {
        var page = new Shipping { Refuse = true };
        var rendered = Rendered.Render(page);

        await Assert.ThrowsAsync<InvalidOperationException>(() => page.ShipAll.Run());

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

        var label = await page.Label.Run(7);

        Assert.Equal("label-7", label);
        Assert.Equal("label-7", Assert.IsType<Done<string>>(page.Label.State.Value).Data);
    }

    [Fact]
    public async Task A_command_is_a_click_handler()
    {
        var page = new Shipping();
        var rendered = Rendered.Render(page);
        page.Finish();

        await rendered.Click("Ship all");

        Assert.False(page.ShipAll.IsRunning);
        Assert.True(page.ShipAll.State is Done);
    }

    [Fact]
    public void A_command_with_an_answer_shows_none_before_its_first_send()
    {
        var printer = new Printer();

        var rendered = Rendered.Render(printer);

        rendered.Shows("Idle 7:ready");
    }

    [Fact]
    public async Task A_run_for_a_row_it_is_running_for_joins_that_run()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var first = printer.Print.Run(7);

        var second = printer.Print.Run(7);
        rendered.Shows("Running(7) 7:running");
        printer.Finish("label-a");

        Assert.Equal(["label-a", "label-a"], await Task.WhenAll(first, second));
        Assert.Equal(1, printer.Printed);
        rendered.Shows("Done(label-a) 7:ready");
    }

    [Fact]
    public async Task Different_arguments_run_beside_each_other_and_the_state_is_the_last_one_to_begin()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var seventh = printer.Print.Run(7);
        var eighth = printer.Print.Run(8);
        rendered.Shows("Running(8) 7:running");

        printer.Finish("label-7");
        await seventh;
        rendered.Shows("Running(8) 7:ready");
        printer.Finish("label-8");
        await eighth;

        rendered.Shows("Done(label-8) 7:ready");
    }

    [Fact]
    public async Task A_run_after_the_last_one_ended_runs_again()
    {
        var printer = new Printer();
        Rendered.Render(printer);
        var first = printer.Print.Run(7);
        printer.Finish("label-a");
        await first;

        var second = printer.Print.Run(7);
        printer.Finish("label-b");

        Assert.Equal("label-b", await second);
        Assert.Equal(2, printer.Printed);
    }

    [Fact]
    public async Task A_refusal_is_refused_with_its_sentence_and_a_fault_is_faulted_and_reset_forgets_both()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var refused = printer.Print.Run(1);
        printer.Fail(new OutOfPaper());
        await Assert.ThrowsAsync<OutOfPaper>(() => refused);
        rendered.Shows("Refused(There is no paper.) 7:ready");
        var faulted = printer.Print.Run(2);
        printer.Fail(new InvalidOperationException("jammed"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => faulted);
        rendered.Shows("Faulted(jammed) 7:ready");

        printer.Print.Reset();

        rendered.Shows("Idle 7:ready");
    }

    [Fact]
    public async Task A_command_called_off_has_not_failed_and_is_free_again()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var printed = printer.Print.Run(1);

        printer.Fail(new OperationCanceledException());
        await Assert.ThrowsAsync<OperationCanceledException>(() => printed);

        rendered.Shows("Idle 7:ready");
    }

    [Fact]
    public async Task What_a_reset_forgot_does_not_come_back_as_its_run_ends()
    {
        var printer = new Printer();
        var rendered = Rendered.Render(printer);
        var printed = printer.Print.Run(1);

        printer.Print.Reset();
        printer.Finish("label-1");
        await printed;

        rendered.Shows("Idle 7:ready");
    }

    [Fact]
    public async Task What_follows_a_success_is_handed_the_answer_before_it_is_done_and_nothing_follows_a_failure()
    {
        var printer = new Printer();
        Rendered.Render(printer);
        var failing = printer.Print.Run(1);
        printer.Fail(new InvalidOperationException("jammed"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing);

        var printed = printer.Print.Run(2);
        printer.Finish("label-2");
        await printed;

        Assert.Equal(["label-2 while Running(2)"], printer.Followed);
    }

    // It would join the run it is part of, and neither would ever end.
    [Fact]
    public async Task A_command_that_runs_itself_for_the_same_argument_is_told_so_instead_of_waiting_for_ever()
    {
        Command<int> count = null!;
        count = new Command<int>(static _ => Task.CompletedTask);
        count.OnSuccess(() => count.Run(1));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => count.Run(1));

        Assert.Contains("runs itself", refused.Message, StringComparison.Ordinal);
        Assert.False(count.IsRunning(1));
    }

    [Fact]
    public async Task What_follows_a_run_may_run_the_command_for_another_argument()
    {
        var ran = new List<int>();
        Command<int, int> count = null!;
        count = new Command<int, int>(n =>
        {
            ran.Add(n);
            return Task.FromResult(n);
        });
        count.OnSuccess(n => n < 3 ? count.Run(n + 1) : Task.CompletedTask);

        await count.Run(1);

        Assert.Equal([1, 2, 3], ran);
    }

    [Fact]
    public async Task A_form_takes_a_command_over_its_request_as_its_submit()
    {
        var page = new NamePage();
        var rendered = Rendered.Render(page);

        await rendered.On("form").Submit();

        Assert.Equal(["Tea"], page.Saved);
        Assert.True(page.Save.State is Done);
    }

#pragma warning disable CA1710, S3376, RCS1194 // a refusal, named by what it says
    private sealed class OutOfPaper : Conflict
#pragma warning restore CA1710, S3376, RCS1194
    {
        public override string Sentence => "There is no paper.";
    }

    private sealed class Naming
    {
        public string Name { get; set; } = "Tea";
    }

    private sealed partial class NamePage : Component
    {
        private readonly Naming _model = new();

        public List<string> Saved { get; } = [];

        public Command<Naming> Save => Command((Naming naming) =>
        {
            Saved.Add(naming.Name);
            return Task.CompletedTask;
        });

        protected override Component? Render() => Form.Model(_model).OnSubmit(Save)[Input.Bind(() => _model.Name), Button.Type(ButtonType.Submit)["Save"]];
    }

    private sealed partial class Printer : Component
    {
        private readonly ConcurrentQueue<TaskCompletionSource<string>> _jobs = new();

        public int Printed { get; private set; }

        public List<string> Followed { get; } = [];

        public Command<int, string> Print => Command((int id) =>
        {
            Printed++;
            var job = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _jobs.Enqueue(job);
            return job.Task;
        }).OnSuccess(label => Followed.Add($"{label} while {Shown}"));

        private string Shown => Print.State switch
        {
            Idle => "Idle",
            Running<int> running => $"Running({running.Argument})",
            Done<string> done => $"Done({done.Data})",
            Refused refused => $"Refused({refused.Sentence})",
            Faulted faulted => $"Faulted({faulted.Error.Message})",
        };

        public void Finish(string label) => Next().SetResult(label);

        public void Fail(Exception why) => Next().SetException(why);

        protected override Component? Render() => P[$"{Shown} 7:{(Print.IsRunning(7) ? "running" : "ready")}"];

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
                P[ShipAll.IsRunning ? "shipping" : "idle"],
                P[ShipAll.State is Faulted fault ? "error:" + fault.Error.Message : null],
                P[$"7:{(Ship.IsRunning(7) ? "pending" : "ready")} 8:{(Ship.IsRunning(8) ? "pending" : "ready")}"],
                Button.OnClick(ShipAll)["Ship all"],
                Button.OnClick(() => Ship.Run(7))["Ship 7"]
            ];
    }
}
