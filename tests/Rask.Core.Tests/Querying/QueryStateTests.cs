#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Collections.Concurrent;
using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

using static Rask.Markup;

/// <summary>
///     What a query shows while it reads: its status, a fault tried again, an error kept beside the rows it had, a read
///     shared by a second reload, the rows before while new values load, and a read stopped when its page leaves or its
///     session changes hands.
/// </summary>
public sealed class QueryStateTests
{
    private const string OnScreen = "Loaded(level:1) fetching:False";

    [Fact]
    public void A_loaded_query_is_a_success_with_nothing_on_its_way()
    {
        var stock = new Stock();

        var rendered = Rendered.Render(stock);

        rendered.Shows(OnScreen);
    }

    [Fact]
    public void A_refused_read_is_an_error_with_no_rows()
    {
        var stock = new Stock();
        stock.Answer(_ => throw new KeyNotFoundException("no such aisle"));

        var rendered = Rendered.Render(stock);

        rendered.Shows("Failed(no such aisle) fetching:False");
        Assert.Equal(1, stock.Reads);
    }

    [Fact]
    public void A_passing_fault_is_tried_again_and_the_rows_land()
    {
        var stock = new Stock();
        stock.Answer(_ => throw new InvalidOperationException("the network blinked"));

        var rendered = Rendered.Render(stock);

        rendered.Shows("Loaded(level:2)");
        Assert.Equal(2, stock.Reads);
    }

    [Fact]
    public void A_fault_that_stays_is_shown_after_the_third_attempt()
    {
        var stock = new Stock();
        stock.Answer(_ => throw new InvalidOperationException("down"));
        stock.Answer(_ => throw new InvalidOperationException("down"));
        stock.Answer(_ => throw new InvalidOperationException("down"));

        var rendered = Rendered.Render(stock);
        rendered.Patience = TimeSpan.FromSeconds(15);

        rendered.Shows("Failed(down) fetching:False");
        Assert.Equal(3, stock.Reads);
    }

    [Fact]
    public void A_first_read_on_its_way_is_loading_and_the_rows_before_stand_in_for_another_ones()
    {
        var stock = new Stock();
        var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stock.Answer(_ => first.Task);
        var rendered = Rendered.Render(stock);
        rendered.Shows("Pending fetching:True");
        first.SetResult("aisle:1");
        rendered.Shows("Loaded(aisle:1) fetching:False");

        var second = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stock.Answer(_ => second.Task);
        stock.GoTo(aisle: 2);
        rendered.Shows("Loaded(aisle:1, placeholder) fetching:True");
        second.SetResult("aisle:2");

        rendered.Shows("Loaded(aisle:2) fetching:False");
    }

    [Fact]
    public void The_state_is_one_object_as_long_as_it_says_the_same()
    {
        var stock = new Stock();
        Rendered.Render(stock).Shows(OnScreen);

        Assert.Same(stock.Level.State.Value, stock.Level.State.Value);
    }

    [Fact]
    public async Task A_failed_reread_keeps_the_rows_it_had_and_awaiting_it_hands_them_back()
    {
        var stock = new Stock();
        var rendered = Rendered.Render(stock);
        rendered.Shows(OnScreen);
        stock.Answer(_ => throw new KeyNotFoundException("gone"));

        await stock.Level.Reload();
        var rows = await stock.Level;

        rendered.Shows("Loaded(level:1, error gone) fetching:False");
        Assert.Equal("level:1", rows);
    }

    [Fact]
    public async Task Awaiting_a_query_whose_read_is_refused_hands_on_its_error()
    {
        var stock = new Stock();
        stock.Answer(_ => throw new KeyNotFoundException("no such aisle"));
        Rendered.Render(stock).Shows("Failed(");

        var error = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await stock.Level);

        Assert.Equal("no such aisle", error.Message);
    }

    [Fact]
    public async Task Reloading_while_a_read_is_on_its_way_waits_for_that_same_read()
    {
        var stock = new Stock();
        Rendered.Render(stock).Shows(OnScreen);
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stock.Answer(_ => gate.Task);
        var first = stock.Level.Reload();

        var second = stock.Level.Reload();
        gate.SetResult("level:held");
        await second.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Same(first, second);
        Assert.Equal(2, stock.Reads);
        Assert.Equal("level:held", await stock.Level);
    }

    [Fact]
    public void A_save_landing_while_a_read_is_on_its_way_reads_again_once_it_lands()
    {
        var stock = new Stock();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stock.Answer(_ => gate.Task);
        var rendered = Rendered.Render(stock);
        rendered.Shows("fetching:True");

        QueryChanges.Saved([typeof(Crate)], QueryChanges.Next(), Clock.Now);
        gate.SetResult("level:before the save");

        rendered.Shows("Loaded(level:2)");
        Assert.Equal(2, stock.Reads);
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_read_on_its_way()
    {
        var stock = new Stock();
        stock.Answer(Never);
        var shown = true;
        var rendered = Rendered.Render(() => Div[shown ? stock : null]);
        var reading = stock.Level.Reload();

        shown = false;
        rendered.Render();
        await reading.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(1, stock.Reads);
        Assert.False(stock.Level.IsFetching);
        Assert.True(stock.Level.State is Pending);
    }

    [Fact]
    public async Task Waiting_to_try_again_stops_once_the_page_is_left()
    {
        var stock = new Stock();
        stock.Answer(_ => throw new InvalidOperationException("the network blinked"));
        var shown = true;
        var rendered = Rendered.Render(() => Div[shown ? stock : null]);
        var reading = stock.Level.Reload();

        shown = false;
        rendered.Render();
        await reading.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(1, stock.Reads);
        Assert.True(stock.Level.State is Pending);
    }

    [Fact]
    public async Task A_query_whose_page_has_gone_reads_nothing_more()
    {
        var stock = new Stock();
        var shown = true;
        var rendered = Rendered.Render(() => Div[shown ? stock : null]);
        rendered.Shows("Loaded(level:1)");
        shown = false;
        rendered.Render();

        await stock.Level.Reload();
        QueryChanges.Saved([typeof(Crate)], QueryChanges.Next(), DateTimeOffset.MaxValue);

        Assert.Equal(1, stock.Reads);
        Assert.Equal("level:1", stock.Level.Data);
    }

    [Theory]
    [InlineData("rows")]
    [InlineData("failure")]
    [InlineData("cancellation")]
    public async Task What_a_read_brings_after_the_session_changed_hands_is_dropped(string outcome)
    {
        var stock = new Stock();
        var rendered = Rendered.Render(stock);
        rendered.Shows(OnScreen);
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stock.Answer(Late(gate, outcome));
        var reading = stock.Level.Reload();

        QueryChanges.Forget(rendered);
        Land(gate, outcome);
        await reading.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        rendered.Shows("Loaded(level:3)");
        Assert.DoesNotContain("stale", rendered.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_save_told_twice_reads_once()
    {
        var stock = new Stock();
        var rendered = Rendered.Render(stock);
        rendered.Shows(OnScreen);
        var change = QueryChanges.Next();
        QueryChanges.Saved([typeof(Crate)], change, DateTimeOffset.MaxValue);
        rendered.Shows("Loaded(level:2)");

        QueryChanges.Saved([typeof(Crate)], change, DateTimeOffset.MaxValue);
        rendered.Render();

        rendered.Shows("Loaded(level:2)");
        Assert.Equal(2, stock.Reads);
    }

    [Fact]
    public void A_save_committed_before_the_rows_were_read_reads_nothing()
    {
        var stock = new Stock();
        var rendered = Rendered.Render(stock);
        rendered.Shows(OnScreen);

        QueryChanges.Saved([typeof(Crate)], QueryChanges.Next(), DateTimeOffset.MinValue);
        rendered.Render();

        rendered.Shows(OnScreen);
        Assert.Equal(1, stock.Reads);
    }

    [Fact]
    public void Saves_without_a_number_each_read_again()
    {
        var stock = new Stock();
        var rendered = Rendered.Render(stock);
        rendered.Shows(OnScreen);
        QueryChanges.Saved([typeof(Crate)], 0, DateTimeOffset.MaxValue);
        rendered.Shows("Loaded(level:2)");

        QueryChanges.Saved([typeof(Crate)], 0, DateTimeOffset.MaxValue);

        rendered.Shows("Loaded(level:3)");
    }

    [Fact]
    public async Task An_event_no_query_names_reads_nothing()
    {
        var stock = new Stock();
        Rendered.Render(stock).Shows(OnScreen);

        await stock.ReloadOn(new Restocked());

        Assert.Equal(1, stock.Reads);
    }

    [Fact]
    public void A_component_that_never_rendered_has_no_query_to_reload()
    {
        var stock = new Stock();

        var reloading = stock.ReloadOn(new Restocked());

        Assert.True(reloading.IsCompletedSuccessfully);
        Assert.Equal(0, stock.Reads);
    }

    [Fact]
    public async Task An_event_named_without_a_filter_reads_again_on_every_one()
    {
        var shelf = new Shelf();
        var rendered = Rendered.Render(shelf);
        rendered.Shows("items:1");

        await shelf.ReloadOn(new Restocked());
        await shelf.ReloadOn(new Restocked());

        rendered.Shows("items:3");
    }

    [Fact]
    public async Task An_event_of_a_type_the_query_does_not_name_reads_nothing()
    {
        var shelf = new Shelf();
        Rendered.Render(shelf).Shows("items:1");

        await shelf.ReloadOn(new Counted());

        Assert.Equal(1, shelf.Reads);
    }

    [Fact]
    public void A_plain_lambda_query_is_the_same_query_on_every_read()
    {
        var counter = new Counter();

        var rendered = Rendered.Render(counter);

        rendered.Shows("count:42");
        Assert.Same(counter.Count, counter.Count);
    }

    private static async Task<string> Never(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return "never";
    }

    // A read that ignores its cancellation and waits for the gate — or, for "cancellation", one that stops when told to.
    private static Func<CancellationToken, Task<string>> Late(TaskCompletionSource<string> gate, string outcome)
    {
        if (string.Equals(outcome, "cancellation", StringComparison.Ordinal))
        {
            return Never;
        }

        return _ => gate.Task;
    }

    private static void Land(TaskCompletionSource<string> gate, string outcome)
    {
        if (string.Equals(outcome, "rows", StringComparison.Ordinal))
        {
            gate.SetResult("stale");
        }
        else if (string.Equals(outcome, "failure", StringComparison.Ordinal))
        {
            gate.SetException(new KeyNotFoundException("stale"));
        }
    }

    private sealed record Crate;

    private sealed record Restocked;

    private sealed record Counted;

    private sealed partial class Stock : Component
    {
        private readonly ConcurrentQueue<Func<CancellationToken, Task<string>>> _answers = new();
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public int Aisle { get; set; } = 1;

        public Query<string> Level => Query(
            new QuerySite([typeof(Crate)], static c => [((Stock)c).Aisle]),
            ct =>
            {
                var read = Interlocked.Increment(ref _reads);
                return _answers.TryDequeue(out var answer) ? answer(ct) : Task.FromResult($"level:{read}");
            });

        public void GoTo(int aisle)
        {
            Aisle = aisle;
            StateHasChanged();
        }

        /// <summary>What the next read answers, in place of <c>level:{n}</c>.</summary>
        public void Answer(Func<CancellationToken, Task<string>> answer) => _answers.Enqueue(answer);

        protected override Component? Render() =>
            P[$"{Shown} fetching:{Level.IsFetching}"];

        private string Shown => Level.State switch
        {
            Pending => "Pending",
            Failed failed => $"Failed({failed.Error.Message})",
            Loaded<string> loaded => $"Loaded({loaded.Data}{(loaded.IsPlaceholder ? ", placeholder" : "")}"
                                     + $"{(loaded.Error is { } error ? $", error {error.Message}" : "")})",
        };
    }

    private sealed partial class Shelf : Component
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public Query<string> Items => Query(
            new QuerySite([typeof(Crate)], null),
            _ => Task.FromResult($"items:{Interlocked.Increment(ref _reads)}")).On<Restocked>();

        protected override Component? Render() => P[Items.Data ?? "none"];
    }

    private sealed partial class Counter : Component
    {
        public Query<int> Count => Query(() => 42);

        protected override Component? Render() => P[$"count:{Count.Data}"];
    }
}
