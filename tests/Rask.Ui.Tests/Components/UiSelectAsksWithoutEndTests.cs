using System.Linq.Expressions;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Data;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     Two selects beside each other, each handed rows the page asks for anew in every render — TA's fueling editor, whose
///     drivers and vehicles are those holding a chip at the fueling's moment. An answer draws the page, and the page hands
///     both selects a new source: one that asks the same thing is not asked again, and one that asks something else in every
///     render stops being asked, with the select and what differs named.
/// </summary>
/// <remarks>TA, 2026-12-17: 55 renders a second from one page, each reading both lists, until the database had no connection left.</remarks>
public sealed class UiSelectAsksWithoutEndTests
{
    private const int MostInARow = 5;

    private static readonly string[] Held = ["Alfa"];

    [Fact]
    public async Task Two_selects_whose_filter_is_an_expression_built_in_every_render_are_asked_once_each()
    {
        var (order, asked) = (new Order(), new Asked());
        var page = Acting.Render(() => Fragment[
            Ui.Select.Bind(() => order.DriverId).Choices(asked.Of("driver", HoldingAt(3))),
            Ui.Select.Bind(() => order.VehicleId).Choices(asked.Of("vehicle", HoldingAt(3)))]);

        await page.Settled();
        await Acting.Act(page);
        await page.Settled();

        Assert.Equal(["driver", "vehicle"], asked.All.Order(StringComparer.Ordinal));

        static IChoiceSource<int> HoldingAt(int moment)
        {
            var inForce = InForce(moment);
            return ClubBoat.Where(boat => Held.AsQueryable().Any(inForce)).Choices(boat => boat.Id, boat => boat.Name);
        }
    }

    [Fact]
    public async Task Two_selects_whose_filter_reads_the_clock_stop_being_asked_and_the_log_names_each_and_the_clock()
    {
        var (order, asked) = (new Order(), new Asked());
        List<RaskDiagnosticEvent> said = [];
        using var capture = RaskDiagnostics.Capture(e =>
        {
            lock (said)
            {
                said.Add(e);
            }
        });
        var page = Acting.Render(() => Fragment[
            Ui.Select.Bind(() => order.DriverId).Choices(asked.Of("driver", Now())),
            Ui.Select.Bind(() => order.VehicleId).Choices(asked.Of("vehicle", Now()))]);

        await page.Settled();

        // The rule's own bound, however the two answers and the renders interleave: each is asked as it mounts and at most
        // five times more, since no answer ever stands — every render hands over another question.
        Assert.Equal(1 + MostInARow, asked.All.Count(static name => name == "driver"));
        Assert.Equal(1 + MostInARow, asked.All.Count(static name => name == "vehicle"));
        var warnings = said.Where(static e => e.Category == "Rask.Ui").ToArray();
        Assert.All(warnings, static e => Assert.Equal(RaskLogLevel.Warning, e.Level));
        Assert.Single(warnings, static e => e.Message.Contains("select of order.DriverId", StringComparison.Ordinal));
        Assert.Single(warnings, static e => e.Message.Contains("select of order.VehicleId", StringComparison.Ordinal));
        Assert.All(warnings, static e => Assert.Contains("(Ticker.Now is another every time)", e.Message, StringComparison.Ordinal));

        static IChoiceSource<int> Now() =>
            ClubBoat.Where(boat => boat.Id < Ticker.Now).Choices(boat => boat.Id, boat => boat.Name);
    }

    [Fact]
    public async Task A_select_that_stopped_being_asked_is_asked_again_once_its_reader_does_something()
    {
        var (order, asked) = (new Order(), new Asked());
        var page = Acting.Render(() =>
            Ui.Select.Bind(() => order.DriverId).Choices(asked.Of("driver", ClubBoat.Where(boat => boat.Id < Ticker.Now).Choices(boat => boat.Id, boat => boat.Name))));
        await page.Settled();
        var before = asked.All.Length;

        await Acting.Act(page);

        Assert.True(asked.All.Length > before, "the select was not asked again after the reader's press.");
        await page.Settled();
    }

    // A component that polls draws the page from its own hook, never from outside: each poll's question is answered and
    // that answer stands, so the next is the first of a new row however many there have been.
    [Fact]
    public async Task A_select_whose_question_a_poll_changes_now_and_then_is_asked_for_every_poll()
    {
        var (order, asked) = (new Order(), new Asked());
        var poll = 0;
        var page = Acting.Render(() =>
        {
            var upTo = poll;
            return Ui.Select.Bind(() => order.DriverId).Choices(asked.Of("poll " + poll, ClubBoat.Where(boat => boat.Id <= upTo).Choices(boat => boat.Id, boat => boat.Name)));
        });
        await page.Settled();

        for (poll = 1; poll <= MostInARow * 4; poll++)
        {
            ((IRenderHandle)page).AskedAfter(Div, new Poll());
            page.Render();
            await page.Settled();
            Assert.Contains("poll " + poll, page.Html, StringComparison.Ordinal);
        }

        Assert.Equal(1 + (MostInARow * 4), asked.All.Length);
    }

    [Fact]
    public async Task A_page_that_reads_in_steps_is_asked_at_every_step_and_shows_the_last_ones_rows()
    {
        var (order, asked) = (new Order(), new Asked());
        var step = 0;
        var page = Acting.Render(() =>
        {
            // Three questions, one a render, as ids read in steps give: then nothing changes any more.
            step = Math.Min(step + 1, 3);
            var upTo = step;
            return Ui.Select.Bind(() => order.DriverId).Choices(asked.Of("step " + step, ClubBoat.Where(boat => boat.Id <= upTo).Choices(boat => boat.Id, boat => boat.Name)));
        });

        await page.Settled();

        Assert.Equal(["step 1", "step 2", "step 3"], asked.All);
        Assert.Contains("step 3", page.Html, StringComparison.Ordinal);
    }

    // TA, 2026-12-29: with each read taking 1.5 s one page had 832 of them at the database at once, and its pickers stood
    // empty, since every answer was out of date as it came.
    [Fact]
    public async Task A_question_asked_since_cancels_the_read_of_the_one_before_and_the_last_answer_stays_until_the_next()
    {
        var (order, slow) = (new Order(), new Slow());
        var page = Acting.Render(() => Ui.Select.Bind(() => order.DriverId).Choices(slow));
        Assert.Contains("Loading...", page.TextOf("[data-ui-listbox-empty]"), StringComparison.Ordinal);
        slow.Answer("", "Alfa");
        await page.Settled();

        var a = page.On("[data-ui-select-search] input").Raise("pause", "{\"value\":\"a\"}");
        var ab = page.On("[data-ui-select-search] input").Raise("pause", "{\"value\":\"ab\"}");

        // Over once its read is stopped: left reading, it would be over only when the database answered it.
        await a.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(1, slow.Reading);
        page.Render();
        Assert.Contains("Alfa", page.Html, StringComparison.Ordinal);

        slow.Answer("ab", "Abel");
        await ab;
        Assert.Contains("Abel", page.Html, StringComparison.Ordinal);
        Assert.Equal(0, slow.Reading);
    }

    private static Expression<Func<string, bool>> InForce(int moment) => name => name.Length > moment;

    // A hook that has polled since a render three deep in its row.
    private sealed class Poll : IHookContext
    {
        public int Depth => 3;

        public PageTurn? Turn => null;

        public bool Polls() => false;
    }

    private sealed class Order
    {
        public int? DriverId { get; set; }

        public int? VehicleId { get; set; }
    }

    // A clock that never says the same twice, as the wall clock in two renders.
    private static class Ticker
    {
        private static int _now;

        public static int Now => Interlocked.Increment(ref _now);
    }

    // A read face's question, answered here and after an await, as a database answers it: every answer is a render.
    private sealed class Asked
    {
        private readonly List<string> _all = [];

        public string[] All
        {
            get
            {
                lock (_all)
                {
                    return [.. _all];
                }
            }
        }

        public IChoiceSource<int> Of(string name, IChoiceSource<int> source) => new Source(this, name, source.Question);

        private sealed class Source(Asked asked, string name, object? question) : IChoiceSource<int>
        {
            public object? Question => question;

            public async Task<ChoiceRowPage<int>> Page(
                string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
            {
                lock (asked._all)
                {
                    asked._all.Add(name);
                }

                await Task.Yield();
                return new ChoiceRowPage<int>([new ChoiceRow<int>(1, name)], 1, []);
            }

            public Task<ChoiceRow<int>?> Find(int key, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(null);
        }
    }

    // A database that answers when the test says, and stops a read whose token is cancelled, as a provider does.
    private sealed class Slow : IChoiceSource<int>
    {
        private readonly Dictionary<string, TaskCompletionSource<ChoiceRowPage<int>>> _reads = new(StringComparer.Ordinal);
        private int _reading;

        /// <summary>How many reads are at the database.</summary>
        public int Reading => Volatile.Read(ref _reading);

        public void Answer(string typed, string name) =>
            Read(typed).SetResult(new ChoiceRowPage<int>([new ChoiceRow<int>(1, name)], 1, []));

        public async Task<ChoiceRowPage<int>> Page(
            string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            // The caller passes no token, and the read finds the question's own, as every read of Rask.Data does.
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

        public Task<ChoiceRow<int>?> Find(int key, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(null);

        private TaskCompletionSource<ChoiceRowPage<int>> Read(string typed)
        {
            lock (_reads)
            {
                if (!_reads.TryGetValue(typed, out var read))
                {
                    _reads[typed] = read = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                return read;
            }
        }
    }
}
