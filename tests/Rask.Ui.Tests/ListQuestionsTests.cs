using System.Text.Json;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Testing;
using static UiTests.Companies;

namespace UiTests;

/// <summary>When a list asks its source, what it asks, and which answer it keeps.</summary>
public sealed partial class ListQuestionsTests : ComponentTest
{
    private const string Field = "[role=\"combobox\"]";

    private const string Empty = "[data-slot=\"combobox-empty\"]";

    private readonly Freight _order = new();

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-text")!)];

    private static Task Type(Rendered page, string text) => page.On(Field).Raise("pause", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    private Rendered Combobox(Companies companies) => Render(() => Ui.Combobox.Bind(() => _order.Company).Items(companies.Source()));

    [Fact]
    public async Task What_is_typed_is_asked_trimmed_after_a_pause_the_browser_counts()
    {
        var companies = new Companies(200);
        var page = Combobox(companies);

        await Type(page, " 12 ");

        Assert.Equal("150", page.Find(Field).Attribute("data-rask-debounce"));
        Assert.Equal(["", "12"], companies.Asked.Select(static asked => asked.Typed));
    }

    [Fact]
    public async Task A_pause_that_ends_on_the_same_words_asks_nothing_again()
    {
        var companies = new Companies(200);
        var page = Combobox(companies);

        await Type(page, "12");
        await Type(page, "12");

        Assert.Equal(2, companies.Asked.Count);
    }

    [Fact]
    public void The_field_says_it_waits_the_moment_it_asks_and_one_that_asks_nothing_does_not()
    {
        var asks = Combobox(new Companies(200));
        var holds = Render(() => Ui.Combobox.Bind(() => _order.Lane).Items(["North"]));

        Assert.NotNull(asks.Find(Field).Attribute("data-rask-loading-now"));
        Assert.Null(holds.Find(Field).Attribute("data-rask-loading-now"));
    }

    [Fact]
    public async Task An_empty_answer_says_so_and_words_of_the_apps_own_take_its_place()
    {
        var companies = new Companies(20);
        var page = Combobox(companies);
        var own = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(companies.Source())[Ui.ComboboxInput, Ui.ComboboxContent[Ui.ComboboxEmpty["No such company."], Ui.ComboboxList]]);

        await Type(page, "zzz");
        await Type(own, "zzz");

        Assert.Empty(Rows(page));
        Assert.Null(page.Find(Empty).Attribute("data-hidden"));
        Assert.NotNull(page.Find(Empty).Attribute("data-rask-list-loading"));
        Assert.Contains("No such company.", own.TextOf(Empty), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_search_that_misses_the_answer_shows_what_it_finds_and_an_emptied_one_puts_the_answer_first()
    {
        var companies = new Companies(200);
        _order.Company = 150;
        var page = Combobox(companies);

        await Type(page, "12");
        var found = Rows(page);
        await Type(page, "");

        Assert.DoesNotContain(NameOf(150), found);
        Assert.Equal([NameOf(150), NameOf(1)], Rows(page)[..2]);
    }

    [Fact]
    public async Task A_page_that_reads_in_steps_is_asked_at_every_step_and_shows_the_last_ones_rows()
    {
        var companies = new Companies(20);
        var step = 0;
        var page = Render(() =>
        {
            step = Math.Min(step + 1, 3);
            return Ui.Combobox.Bind(() => _order.Company).Items(companies.Among(Enumerable.Range(1, step)));
        });

        for (var read = 0; read < 4; read++)
        {
            page.Render();
            await page.Settled();
        }

        Assert.Equal([NameOf(1), NameOf(2), NameOf(3)], Rows(page));
        Assert.Equal(3, companies.Asked.Count);
    }

    [Fact]
    public async Task A_list_that_stopped_asking_asks_again_once_its_reader_does_something()
    {
        var companies = new Companies(20);
        using var quiet = RaskDiagnostics.Capture(static _ => { });
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(companies.AsOf(new object())));
        await page.Settled();
        var before = companies.Asked.Count;

        await Type(page, "3");
        await page.Settled();

        Assert.True(companies.Asked.Count > before);
    }

    [Fact]
    public async Task A_question_asked_since_cancels_the_read_of_the_one_before()
    {
        var slow = new Slow();
        var page = Render(() => Ui.Combobox.Bind(() => _order.Company).Items(slow));
        slow.Answer("", "Alfa");
        await page.Settled();

        var a = Type(page, "a");
        var ab = Type(page, "ab");
        await a.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var (reading, meanwhile) = (slow.Reading, Rows(page));
        slow.Answer("ab", "Abel");
        await ab;

        Assert.Equal(1, reading);
        Assert.Equal(["Alfa"], meanwhile);
        Assert.Equal(["Abel"], Rows(page));
        Assert.Equal(0, slow.Reading);
    }

    [Fact]
    public async Task A_page_asked_for_older_words_is_dropped()
    {
        var companies = new Companies(500);
        var page = Combobox(companies);
        var gate = companies.Gate = new TaskCompletionSource();
        var scrolled = page.On("[data-rask-list-window]").Raise("scroll", "{\"target\":{\"scrollTop\":1400,\"clientHeight\":252,\"scrollHeight\":14000}}");
        companies.Gate = null;

        await Type(page, "49");
        gate.SetResult();
        await scrolled;

        Assert.All(Rows(page), static row => Assert.Contains("49", row, StringComparison.Ordinal));
    }

    // A database that answers when the test says, and stops a read whose token is cancelled, as a provider does.
    private sealed class Slow : IChoiceSource<int>
    {
        private readonly Dictionary<string, TaskCompletionSource<ChoiceRowPage<int>>> _reads = new(StringComparer.Ordinal);
        private int _reading;

        public int Reading => Volatile.Read(ref _reading);

        public void Answer(string typed, string name) => Read(typed).SetResult(new ChoiceRowPage<int>([new ChoiceRow<int>(1, name)], 1, []));

        public async Task<ChoiceRowPage<int>> Page(string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            var token = Ambient.Or(cancellationToken);
            Interlocked.Increment(ref _reading);
            try
            {
                return await Read(typed).Task.WaitAsync(token).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref _reading);
            }
        }

        public Task<ChoiceRow<int>?> Find(int id, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(null);

        private TaskCompletionSource<ChoiceRowPage<int>> Read(string typed)
        {
            lock (_reads)
            {
                return _reads.TryGetValue(typed, out var read) ? read : _reads[typed] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }
}
