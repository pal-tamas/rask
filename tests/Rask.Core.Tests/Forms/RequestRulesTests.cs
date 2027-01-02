using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Tests.Forms;

// What an entry's request is refused for by rules of its own (RequestRules.Check): its IRules.Rules(), each problem under
// the member it names, and nothing for a request with no rules — attributes on its members are no longer asked.
public sealed class RequestRulesTests
{
    [Fact]
    public async Task A_request_with_no_rules_of_its_own_is_refused_for_nothing()
    {
        var request = new Plain { Name = "" };

        var failures = await RequestRules.Check(request, TestContext.Current.CancellationToken);

        Assert.Empty(failures);
    }

    [Fact]
    public async Task A_request_its_rules_keep_is_refused_for_nothing()
    {
        var request = new Leg { Pickup = 1, Delivery = 2, Stops = [new Stop { Weight = 5 }] };

        var failures = await RequestRules.Check(request, TestContext.Current.CancellationToken);

        Assert.Empty(failures);
    }

    [Fact]
    public async Task A_problem_about_a_member_is_under_that_member_and_one_about_a_row_under_its_path()
    {
        var request = new Leg { Pickup = 3, Delivery = 2, Stops = [new Stop { Weight = 5 }, new Stop { Weight = 0 }] };

        var failures = await RequestRules.Check(request, TestContext.Current.CancellationToken);

        Assert.Equal(
            [(Leg.Backwards, "Delivery"), (Leg.Empty, "Stops[1].Weight")],
            failures.Select(static f => (f.Message, Assert.Single(f.Fields))));
    }

    [Fact]
    public async Task A_problem_about_the_request_as_a_whole_names_no_field()
    {
        var request = new Leg { Pickup = 1, Delivery = 2 };

        var failures = await RequestRules.Check(request, TestContext.Current.CancellationToken);

        var whole = Assert.Single(failures);
        Assert.Equal(Leg.NoStops, whole.Message);
        Assert.Empty(whole.Fields);
    }

    [Fact]
    public async Task A_problem_whose_condition_does_not_hold_is_no_failure()
    {
        var request = new Leg { Pickup = 1, Delivery = 2, Stops = [new Stop { Weight = 5 }], Locked = false };
        var locked = new Leg { Pickup = 1, Delivery = 2, Stops = [new Stop { Weight = 5 }], Locked = true };

        var free = await RequestRules.Check(request, TestContext.Current.CancellationToken);
        var held = await RequestRules.Check(locked, TestContext.Current.CancellationToken);

        Assert.Empty(free);
        Assert.Equal([Leg.IsLocked], held.Select(static f => f.Message));
    }

    [Fact]
    public async Task A_cancelled_check_stops_the_rules_it_is_asking()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var request = new Slow();

        var asked = RequestRules.Check(request, cancelled.Token).AsTask();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
        Assert.False(request.Finished);
    }

    [Fact]
    public async Task A_request_is_required_to_check()
    {
        var check = () => RequestRules.Check(null!, TestContext.Current.CancellationToken).AsTask();

        var thrown = await Record.ExceptionAsync(check);

        Assert.IsType<ArgumentNullException>(thrown);
    }

    private sealed class Plain
    {
        public string Name { get; set; } = "";
    }

    private sealed class Stop
    {
        public int Weight { get; set; }
    }

    private sealed class Leg : IRules
    {
        public const string Backwards = "Delivery is after pickup.";
        public const string Empty = "A stop carries something.";
        public const string NoStops = "A leg has a stop.";
        public const string IsLocked = "The leg is locked.";

        public int Pickup { get; set; }

        public int Delivery { get; set; }

        public bool Locked { get; set; }

        public List<Stop> Stops { get; set; } = [];

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Delivery <= Pickup)
            {
                yield return Problem.At(Delivery, Backwards);
            }

            if (Stops.Count == 0)
            {
                yield return Problem.Whole(NoStops);
            }

            for (var i = 0; i < Stops.Count; i++)
            {
                if (Stops[i].Weight <= 0)
                {
                    var at = i;
                    yield return Problem.At(() => Stops[at].Weight, Empty);
                }
            }

            yield return Problem.When(() => Locked, IsLocked);
        }
    }

    private sealed class Slow : IRules
    {
        public bool Finished { get; private set; }

        public async IAsyncEnumerable<Problem> Rules([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
            Finished = true;
            yield return Problem.Whole("Too slow.");
        }

        IAsyncEnumerable<Problem> IRules.Rules() => Rules();
    }
}
