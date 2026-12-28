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
            ((IRenderHandle)page).AskedAfter(Div, depth: 3);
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

    private static Expression<Func<string, bool>> InForce(int moment) => name => name.Length > moment;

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
}
