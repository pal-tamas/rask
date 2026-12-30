#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Runtime.CompilerServices;
using Rask.Core.Querying;

namespace Rask.Core.Tests.Querying;

using static Rask.Markup;

/// <summary>
///     A query whose read depends on the tenant alone is read once for all of that tenant's open pages — after a save
///     too — and never handed to another tenant; a read of the session's own, a failure and a page that leaves are not
///     shared.
/// </summary>
public sealed class SharedQueryTests
{
    private static readonly AsyncLocal<Guid?> Tenant = new();
    private static readonly Guid Acme = Guid.Parse("0f3c8a51-6f1e-4c55-9d0e-1b2a3c4d5e6f");
    private static readonly Guid Globex = Guid.Parse("7a9e2b10-3c4d-4e5f-8a6b-7c8d9e0f1a2b");

    private static readonly AsyncLocal<object?> Database = new();

    // Rask.Data's module initializer sets the same process-wide hooks. A test beside these that first touches Rask.Data ran it
    // while a read here was on its way, and the pages stopped sharing. A module initializer runs once: here, before a hook is set.
    static SharedQueryTests() => RuntimeHelpers.RunModuleConstructor(typeof(Rask.Data.Db).Module.ModuleHandle);

    public SharedQueryTests()
    {
        SharedQueries.Tenant = static () => Tenant.Value;
        SharedQueries.Database = static () => Database.Value;
    }

    [Fact]
    public void The_same_tenant_of_two_databases_never_shares_a_result()
    {
        var stocks = new Stocks();
        var site = QuerySite.SharedBy([typeof(Package)]);
        using var acme = In(Acme);

        Database.Value = "first database";
        var first = Rendered.Render(new Yards(stocks, site));
        Database.Value = "second database";
        var second = Rendered.Render(new Yards(stocks, site));

        first.Shows($"{Acme}:1");
        second.Shows($"{Acme}:2");
        Assert.Equal(2, stocks.Reads);
    }

    [Fact]
    public void Two_pages_of_a_tenant_read_once_and_once_again_after_a_save()
    {
        var stocks = new Stocks();
        var site = QuerySite.SharedBy([typeof(Package)]);
        using var acme = In(Acme);
        var first = Rendered.Render(new Yards(stocks, site));
        var second = Rendered.Render(new Yards(stocks, site));
        first.Shows($"{Acme}:1");
        second.Shows($"{Acme}:1");

        QueryChanges.Saved([typeof(Package)], QueryChanges.Next(), Clock.Now);

        first.Shows($"{Acme}:2");
        second.Shows($"{Acme}:2");
        Assert.Equal(2, stocks.Reads);
    }

    [Fact]
    public void A_save_landing_while_the_shared_read_is_on_its_way_reads_again_for_every_page()
    {
        var stocks = new Stocks();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        stocks.Answer(_ => gate.Task);
        var site = QuerySite.SharedBy([typeof(Package)]);
        using var acme = In(Acme);
        var first = Rendered.Render(new Yards(stocks, site));
        var second = Rendered.Render(new Yards(stocks, site));
        first.Shows("none error:none");

        QueryChanges.Saved([typeof(Package)], QueryChanges.Next(), Clock.Now);
        gate.SetResult("before the save");

        first.Shows($"{Acme}:2");
        second.Shows($"{Acme}:2");
        Assert.Equal(2, stocks.Reads);
    }

    [Fact]
    public void Another_tenants_page_reads_its_own_and_never_sees_the_first_ones()
    {
        var stocks = new Stocks();
        var site = QuerySite.SharedBy([typeof(Package)]);
        using (In(Acme))
        {
            Rendered.Render(new Yards(stocks, site)).Shows($"{Acme}:1");
        }

        Rendered globex;
        using (In(Globex))
        {
            globex = Rendered.Render(new Yards(stocks, site));
            globex.Shows($"{Globex}:2");
        }

        Assert.DoesNotContain(Acme.ToString(), globex.Html, StringComparison.Ordinal);
        Assert.Equal(2, stocks.Reads);
        Assert.Equal(2, site.Shared!.Count);
    }

    [Fact]
    public void A_read_of_the_sessions_own_is_read_by_every_page()
    {
        var stocks = new Stocks();
        var site = new QuerySite([typeof(Package)], null);
        using var acme = In(Acme);
        var first = Rendered.Render(new Yards(stocks, site));
        first.Shows($"{Acme}:1");

        var second = Rendered.Render(new Yards(stocks, site));

        second.Shows($"{Acme}:2");
        Assert.Equal(2, stocks.Reads);
    }

    [Fact]
    public void With_no_tenant_in_flight_every_page_reads_its_own()
    {
        var stocks = new Stocks();
        var site = QuerySite.SharedBy([typeof(Package)]);
        Rendered.Render(new Yards(stocks, site)).Shows("none-tenant:1");

        var second = Rendered.Render(new Yards(stocks, site));

        second.Shows("none-tenant:2");
        Assert.Equal(0, site.Shared!.Count);
    }

    [Fact]
    public void A_failed_read_is_not_kept_and_the_next_page_reads_again()
    {
        var stocks = new Stocks();
        stocks.Answer(_ => throw new KeyNotFoundException("no yards"));
        var site = QuerySite.SharedBy([typeof(Package)]);
        using var acme = In(Acme);
        var first = Rendered.Render(new Yards(stocks, site));
        first.Shows("error:no yards");

        var second = Rendered.Render(new Yards(stocks, site));

        second.Shows($"{Acme}:2 error:none");
        Assert.Equal(2, stocks.Reads);
    }

    [Fact]
    public async Task Every_page_holding_it_leaving_drops_the_result_and_stops_its_read()
    {
        var stocks = new Stocks();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stocks.Answer(async ct =>
        {
            // Signalled by the read seeing its cancellation, not by a callback registered beside the delay's own:
            // callbacks run last-registered first, so the delay could end the read and dispose that registration
            // before its callback ran.
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            catch (OperationCanceledException)
            {
                stopped.TrySetResult();
                throw;
            }

            return "never";
        });
        var site = QuerySite.SharedBy([typeof(Package)]);
        var (one, other, shown) = (new Yards(stocks, site), new Yards(stocks, site), true);
        using var acme = In(Acme);
        var first = Rendered.Render(() => Div[shown ? one : null]);
        var second = Rendered.Render(() => Div[shown ? other : null]);
        first.Shows("none error:none");
        second.Shows("none error:none");

        shown = false;
        first.Render();
        second.Render();

        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(0, site.Shared!.Count);
        Assert.Equal(1, stocks.Reads);
    }

    // PrinterNotices, a tenant's shared Query(…).On<PrinterBoardChanged>(), showed the printer board read before the
    // event to a page of another session of the partner. Publishing it outdates the shared result for every session: one
    // opening now reads it again, and the sessions handed the event read it once between them.
    [Fact]
    public async Task An_event_a_shared_query_reads_again_on_outdates_the_tenants_result_for_every_session()
    {
        var stocks = new Stocks();
        var site = QuerySite.SharedBy([typeof(Package)]);
        using var acme = In(Acme);
        var (one, other) = (new HeardYards(stocks, site), new HeardYards(stocks, site));
        var first = Rendered.Render(one);
        var second = Rendered.Render(other);
        first.Shows($"{Acme}:1");
        second.Shows($"{Acme}:1");

        LiveEvents.Publish(new Refilled());
        var opened = Rendered.Render(new HeardYards(stocks, site));
        opened.Shows($"{Acme}:2");
        await one.ReloadOn(new Refilled());
        await other.ReloadOn(new Refilled());

        first.Shows($"{Acme}:2");
        second.Shows($"{Acme}:2");
        Assert.Equal(2, stocks.Reads);
    }

    // A tenant's shared read is no session's. Started from one session's handler, a Find inside it would have noted the
    // aggregate for that session's page alone — whichever session's flow happened to start it. It runs on no page.
    [Fact]
    public async Task A_shared_read_runs_on_no_page_even_started_from_a_handler_and_a_sessions_own_read_on_its_page()
    {
        var shared = new PageProbe(QuerySite.SharedBy([typeof(Package)]));
        var own = new PageProbe(new QuerySite([typeof(Package)], null));
        using var acme = In(Acme);
        var sharedPage = Rendered.Render(shared);
        var ownPage = Rendered.Render(own);
        sharedPage.Shows("read 1");
        ownPage.Shows("read 1");

        await sharedPage.Click("Read again");
        await ownPage.Click("Read again");
        sharedPage.Shows("read 2");
        ownPage.Shows("read 2");

        Assert.Equal([false, false], shared.OnAPage);
        Assert.Equal([true, true], own.OnAPage);
    }

    private static Scope In(Guid tenant) => new(tenant);

    private sealed record Package;

    private sealed record Refilled : IEvent;

    // The tenant a test reads in, as the data layer's would be.
    private sealed class Scope : IDisposable
    {
        private readonly Guid? _before = Tenant.Value;

        public Scope(Guid tenant) => Tenant.Value = tenant;

        public void Dispose() => Tenant.Value = _before;
    }

    // The read, counted: what it answers names the tenant it ran in.
    private sealed class Stocks
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Func<CancellationToken, Task<string>>> _answers = new();
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public void Answer(Func<CancellationToken, Task<string>> answer) => _answers.Enqueue(answer);

        public Task<string> Read(CancellationToken cancellationToken)
        {
            var read = Interlocked.Increment(ref _reads);
            return _answers.TryDequeue(out var answer)
                ? answer(cancellationToken)
                : Task.FromResult($"{Tenant.Value?.ToString() ?? "none-tenant"}:{read}");
        }
    }

    private sealed partial class Yards(Stocks stocks, QuerySite site) : Component
    {
        public Query<string> Level => Query(site, stocks.Read);

        protected override Component? Render() => P[$"{Level.Data ?? "none"} error:{Level.Error?.Message ?? "none"}"];
    }

    // The listener table a generated registration installs for HeardYards, installed as a generated one is: once, as the
    // assembly loads, and never taken back. Installed by a test and removed after it, the process's listener table changed
    // under every page the tests beside it mounted and unmounted meanwhile.
    internal static class HeardListeners
    {
        [ModuleInitializer]
        internal static void Install() =>
            EventTable.Process.ReplaceListeners(typeof(HeardListeners), [(typeof(HeardYards), typeof(Refilled), static (component, e) => ((Component)component).ReloadOn(e))]);
    }

    // Whether each read ran on a page: what a Find inside it asks before it notes what it loaded (PageVersions.Page).
    private sealed partial class PageProbe(QuerySite site) : Component
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<bool> _onAPage = new();

        public bool[] OnAPage => [.. _onAPage];

        public Query<string> Level => Query(site, Read);

        protected override Component? Render() =>
            Div[P[Level.Data ?? "none"], Button.OnClick(() => Level.Reload())["Read again"]];

        private Task<string> Read(CancellationToken cancellationToken)
        {
            _onAPage.Enqueue(Rask.Wire.PageVersions.Page is not null);
            return Task.FromResult($"read {_onAPage.Count}");
        }
    }

    // A shared query that reads again when the yards are refilled, as PrinterNotices does on PrinterBoardChanged.
    private sealed partial class HeardYards(Stocks stocks, QuerySite site) : Component
    {
        public Query<string> Level => Query(site, stocks.Read).On<Refilled>();

        protected override Component? Render() => P[$"{Level.Data ?? "none"} error:{Level.Error?.Message ?? "none"}"];
    }
}
