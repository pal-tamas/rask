#pragma warning disable RASK014 // test-defined components constructed directly

namespace Rask.Testing.Tests;

using static Rask.Markup;

// page.Settled(): the in-process wait until nothing the page started is still out — no polling, no sleep.
public sealed partial class SettledTests
{
    private const string Refunds = "12 refunds";

    [Fact]
    public async Task Settled_returns_only_once_the_read_an_OnUpdated_holds_is_released()
    {
        var read = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = Rendered.Render(new Report(read.Task));

        var settling = page.Settled();
        var settledBeforeTheRelease = settling.IsCompleted;
        read.SetResult(Refunds);
        await settling;

        Assert.False(settledBeforeTheRelease);
        Assert.Contains(Refunds, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settled_also_waits_for_the_work_of_what_the_data_mounts()
    {
        var read = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = Rendered.Render(new Report(read.Task, withDetail: true));

        var settling = page.Settled();
        read.SetResult(Refunds);
        await settling;

        Assert.Contains("Detail loaded", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_that_starts_no_work_is_settled_at_once()
    {
        var page = Rendered.Render(() => P["Nothing to load"]);

        var settling = page.Settled();

        Assert.True(settling.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_page_whose_work_never_ends_times_out_naming_the_stalled_work()
    {
        var forever = new Forever();
        var stuck = new Stuck();
        var page = Rendered.Render(() => Div[forever, stuck]);

        var failure = await Assert.ThrowsAsync<PageException>(() => page.Settled(TimeSpan.FromMilliseconds(100)));

        Assert.Contains("did not settle", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Forever (OnMount or OnUpdated)", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Stuck (a Query read)", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_settle_that_ran_out_of_time_leaves_its_work_to_the_next_one()
    {
        var read = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = Rendered.Render(new Report(read.Task));
        await Assert.ThrowsAsync<PageException>(() => page.Settled(TimeSpan.Zero));

        read.SetResult(Refunds);
        await page.Settled();

        Assert.Contains(Refunds, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_settle_out_of_time_with_one_render_owed_says_it_ran_out_of_time()
    {
        var asking = new Asking();
        var page = Rendered.Render(() => asking);
        asking.Ask();

        var failure = await Assert.ThrowsAsync<PageException>(() => page.Settled(TimeSpan.Zero));

        Assert.Contains("a render was still owed", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("every time it renders", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "a render was still owed when the time ran out")]
    [InlineData(1, "a render was still owed when the time ran out")]
    [InlineData(2, "it asks for another render every time it renders (2 renders in a row)")]
    public void Only_a_page_that_asked_again_after_each_of_several_renders_is_said_to_loop(int asked, string said)
    {
        var message = OutOfTime.Say("5s", asked);

        Assert.Contains(said, message, StringComparison.Ordinal);
    }

    // Its rows come from a read the test holds; once they are in, a detail that loads on its own mounts beside them.
    private sealed partial class Report : Component
    {
        private readonly Task<string> _read;
        private readonly Detail? _detail;
        private string? _rows;

        public Report(Task<string> read, bool withDetail = false) => (_read, _detail) = (read, withDetail ? new Detail() : null);

        protected override async Task OnUpdated() => _rows = await _read;

        protected override Component? Render() =>
            _rows is null ? P["Loading…"] : Div[P[_rows], _detail];
    }

    private sealed partial class Detail : Component
    {
        private string _text = "Detail loading…";

        protected override async Task OnMount()
        {
            await Task.Yield();
            _text = "Detail loaded";
        }

        protected override Component? Render() => P[_text];
    }

    private sealed partial class Asking : Component
    {
        public void Ask() => StateHasChanged();

        protected override Component? Render() => P["Asked once"];
    }

    private sealed partial class Forever : Component
    {
        private readonly TaskCompletionSource _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task OnMount() => _never.Task;

        protected override Component? Render() => P["Waiting for ever"];
    }

    private sealed partial class Stuck : Component
    {
        private readonly TaskCompletionSource<string> _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Query<string> Rows => Query(_ => _never.Task);

        protected override Component? Render() => P[Rows.Data ?? "No rows yet"];
    }
}
