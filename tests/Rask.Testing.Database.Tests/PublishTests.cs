using Rask.Core;
using Rask.Core.Routing;
using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

public sealed record BellRang(int Times) : IEvent;

public sealed record ShelfCleared : IEvent;

/// <summary>What the bell is built with: a note of every ring it heard and of every render.</summary>
public sealed class Chimes
{
    public List<int> Heard { get; } = [];

    public int Renders { get; set; }
}

/// <summary>A component that takes a constructor service and hears an event, as an app's bell does.</summary>
[Route("/publish-tests/bell")]
public sealed partial class PublishBell : Component
{
    private readonly Chimes _chimes;
    private int _rings;

    public PublishBell(Chimes chimes) => _chimes = chimes;

    public void On(BellRang rang)
    {
        _chimes.Heard.Add(rang.Times);
        _rings += rang.Times;
    }

    protected override Component? Render()
    {
        _chimes.Renders++;
        return P[$"Rang {_rings}"];
    }
}

/// <summary>The bell on a shelf, which a published event clears: the bell is then off the page.</summary>
public sealed partial class PublishShelf : Component
{
    private bool _cleared;

    public void On(ShelfCleared cleared) => _cleared = true;

    protected override Component? Render()
    {
        if (_cleared)
        {
            return P["Cleared"];
        }

        return PublishBell;
    }
}

/// <summary>What the door's chime waits for: the test opens it.</summary>
public sealed class ChimeGate
{
    private readonly TaskCompletionSource<string> _sound = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<string> Sound => _sound.Task;

    public void Open(string sound) => _sound.SetResult(sound);
}

/// <summary>A door the bell opens: what it then shows loads in its own OnMount.</summary>
public sealed partial class PublishDoor : Component
{
    private bool _rang;

    public void On(BellRang rang) => _rang = true;

    protected override Component? Render()
    {
        if (_rang)
        {
            return PublishChime;
        }

        return P["Quiet"];
    }
}

/// <summary>The chime the door shows once rung, its sound held by the test's gate.</summary>
public sealed partial class PublishChime : Component
{
    private readonly ChimeGate _gate;
    private string _sound = "…";

    public PublishChime(ChimeGate gate) => _gate = gate;

    protected override async Task OnMount() => _sound = await _gate.Sound;

    protected override Component? Render() => P[$"Chime {_sound}"];
}

// page.Publish hands events to a page under test the way a live page hears them: its handlers in one batch, then one render.
public sealed partial class PublishTests : ComponentTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_component_built_with_services_hears_a_published_event_and_renders_again()
    {
        var chimes = new Chimes();
        var page = Render(() => PublishBell, TestServiceProvider.With(chimes));

        var html = await page.Publish(new BellRang(2));

        Assert.Contains("Rang 2", html, StringComparison.Ordinal);
        page.Shows("Rang 2");
        Assert.Equal([2], chimes.Heard);
    }

    [Fact]
    public async Task A_page_visited_by_its_address_hears_a_published_event()
    {
        var chimes = new Chimes();
        var page = Visit("/publish-tests/bell", TestServiceProvider.With(chimes));

        await page.Publish(new BellRang(3));

        page.Shows("Rang 3");
    }

    [Fact]
    public async Task Events_published_together_are_one_batch_and_one_render()
    {
        var chimes = new Chimes();
        var page = Render(() => PublishBell, TestServiceProvider.With(chimes));
        var rendersBefore = chimes.Renders;

        await page.Publish(new BellRang(1), new BellRang(2));

        Assert.Equal([1, 2], chimes.Heard);
        Assert.Equal(rendersBefore + 1, chimes.Renders);
        page.Shows("Rang 3");
    }

    [Fact]
    public async Task A_component_an_earlier_event_takes_off_the_page_hears_nothing()
    {
        var chimes = new Chimes();
        var page = Render(() => PublishShelf, TestServiceProvider.With(chimes));
        page.Shows("Rang 0");

        await page.Publish(new ShelfCleared(), new BellRang(1));
        await page.Publish(new BellRang(2));

        Assert.Empty(chimes.Heard);
        page.Shows("Cleared");
        page.DoesNotShow("Rang");
    }

    [Fact]
    public async Task Another_page_does_not_hear_what_is_published_to_one()
    {
        var mine = new Chimes();
        var theirs = new Chimes();
        var page = Render(() => PublishBell, TestServiceProvider.With(mine));
        var other = Render(() => PublishBell, TestServiceProvider.With(theirs));

        await page.Publish(new BellRang(1));

        Assert.Equal([1], mine.Heard);
        Assert.Empty(theirs.Heard);
        other.Shows("Rang 0");
    }

    [Fact]
    public async Task Settled_after_a_publish_waits_for_the_work_the_event_started()
    {
        var gate = new ChimeGate();
        var page = Render(() => PublishDoor, TestServiceProvider.With(gate));
        await page.Publish(new BellRang(1));

        var settling = page.Settled();
        var settledBeforeTheChime = settling.IsCompleted;
        gate.Open("ding");
        await settling;

        Assert.False(settledBeforeTheChime);
        Assert.Contains("Chime ding", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_transaction_holds_a_published_event_until_it_commits()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        var chimes = new Chimes();
        var page = Render(() => PublishBell, TestServiceProvider.With(chimes));
        var heardInside = -1;

        await Db.Transaction(async () =>
        {
            await page.Publish(new BellRang(4));
            heardInside = chimes.Heard.Count;
        }, cancellationToken: Ct);

        Assert.Equal(0, heardInside);
        Assert.Equal([4], chimes.Heard);
        page.Shows("Rang 4");
    }

    [Fact]
    public async Task A_transaction_that_rolls_back_drops_a_published_event()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        var chimes = new Chimes();
        var page = Render(() => PublishBell, TestServiceProvider.With(chimes));

        var refused = await Record.ExceptionAsync(() => Db.Transaction(async () =>
        {
            await page.Publish(new BellRang(4));
            throw new InvalidOperationException("Refused after the publish.");
        }, cancellationToken: Ct));

        Assert.IsType<InvalidOperationException>(refused);
        Assert.Empty(chimes.Heard);
        page.Shows("Rang 0");
    }
}
