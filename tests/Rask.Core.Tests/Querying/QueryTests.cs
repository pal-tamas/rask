#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

/// <summary>
///     A component's <c>Query(…)</c> member: one query per call site, read again when the values it reads move, when a
///     save of what it reads lands, when an event it hears arrives, or when asked; the previous rows stay on screen
///     until the next land.
/// </summary>
public sealed class QueryTests
{
    [Fact]
    public void The_same_member_hands_back_the_same_query_on_every_read()
    {
        var page = new Orders();
        Rendered.Render(page).Shows("orders:1");

        Assert.Same(page.Rows, page.Rows);
        Assert.Equal(1, page.Reads);
    }

    [Fact]
    public async Task Another_value_of_what_it_reads_reads_again_and_keeps_the_old_rows_meanwhile()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("orders:1 page:1");
        page.Hold();

        await rendered.Click("Next");

        rendered.Shows("orders:1 page:1 previous");
        page.Release();
        rendered.Shows("orders:2 page:2");
    }

    [Fact]
    public async Task Going_back_to_a_value_read_before_reads_it_again()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("page:1");

        await rendered.Click("Next");
        rendered.Shows("page:2");
        await rendered.Click("Back");

        rendered.Shows("orders:3 page:1");
    }

    [Fact]
    public void A_save_of_what_it_reads_reads_it_again()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("orders:1");

        QueryChanges.Saved([typeof(Order)], QueryChanges.Next(), Clock.Now);

        rendered.Shows("orders:2");
    }

    [Fact]
    public void A_save_of_something_else_reads_nothing()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("orders:1");

        QueryChanges.Saved([typeof(Unread)], QueryChanges.Next(), Clock.Now);

        rendered.Shows("orders:1");
        Assert.Equal(1, page.Reads);
    }

    [Fact]
    public async Task Reload_reads_it_again()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("orders:1");

        await rendered.Click("Reload");

        rendered.Shows("orders:2");
    }

    [Fact]
    public async Task An_event_it_hears_reads_it_again_and_one_it_filters_out_does_not()
    {
        var page = new Orders();
        var rendered = Rendered.Render(page);
        rendered.Shows("orders:1");

        await page.ReloadOn(new Shipped(Mine: false));
        rendered.Shows("orders:1");
        await page.ReloadOn(new Shipped(Mine: true));

        rendered.Shows("orders:2");
    }

    [Fact]
    public void A_query_whose_read_fails_shows_the_error_and_no_data()
    {
        var page = new Failing();

        var rendered = Rendered.Render(page);

        rendered.Shows("error:not there");
    }

    [Fact]
    public async Task A_query_can_be_awaited_for_its_data()
    {
        var page = new Orders();
        Rendered.Render(page).Shows("orders:1");

        var rows = await page.Rows;

        Assert.Equal("orders:1 page:1", rows);
    }

    private sealed record Order;

    private sealed record Unread;

    private sealed record Shipped(bool Mine);

    private sealed partial class Orders : Component
    {
        private TaskCompletionSource? _held;
        private int _page = 1;

        public int Reads { get; private set; }

        public Query<string> Rows => Query(
            new QuerySite([typeof(Order)], static c => [((Orders)c)._page]),
            async ct =>
            {
                if (_held is { } held)
                {
                    await held.Task.WaitAsync(ct);
                }

                return $"orders:{++Reads} page:{_page}";
            }).On<Shipped>(e => e.Mine);

        public void Hold() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _held?.TrySetResult();

        protected override Component? Render() =>
            Div[
                P[Rows.Data is { } rows ? rows + (Rows.State is Loaded<string> { IsPlaceholder: true } ? " previous" : "") : "loading"],
                Button.OnClick(() => _page++)["Next"],
                Button.OnClick(() => _page--)["Back"],
                Button.OnClick(() => Rows.Reload())["Reload"]
            ];
    }

    private sealed partial class Failing : Component
    {
        private Query<string> Missing => Query(
            new QuerySite([typeof(Order)], null),
            Task<string> (_) => throw new KeyNotFoundException("not there"));

        protected override Component? Render() =>
            P[Missing.Error is { } error ? "error:" + error.Message : Missing.Data ?? "loading"];
    }
}
