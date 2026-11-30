using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>
///     <c>Db.Transaction</c> on a hand-wired <c>AddRaskData&lt;TContext&gt;()</c> host: what a save announces — its
///     domain events, the data-changed notice to the session — goes out after the commit, and never after a rollback.
/// </summary>
public sealed class DbTransactionHostTests : IAsyncDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly EventRecorder _events = new();
    private readonly ChangeRecorder _changes = new();
    private readonly ServiceProvider _provider;

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): the constructor runs in the
    // flow its test does.
    private readonly IDisposable _db;

    public DbTransactionHostTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_events);
        services.AddScoped<IDataChanges>(_ => _changes);
        services.AddRaskCqrs();
        services.AddRaskData<TestDbContext>();
        services.AddDbContextFactory<TestDbContext>((sp, o) => o
            .UseSqlite(_sqlite.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(_sqlite.ConnectionString));

        _provider = services.BuildServiceProvider();
        using var db = _provider.GetRequiredService<IDbContextFactory<TestDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
        _db = Db.Use(_provider);
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _provider.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task The_events_and_the_change_notice_wait_for_the_commit()
    {
        await using var session = _provider.CreateAsyncScope();
        using var bound = Db.UseScope(session.ServiceProvider);
        int eventsBeforeCommit = -1, changesBeforeCommit = -1;

        await Db.Transaction(async () =>
        {
            await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: TestContext.Current.CancellationToken);
            (eventsBeforeCommit, changesBeforeCommit) = (_events.Events.Count, _changes.Saves.Count);
        }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((0, 0), (eventsBeforeCommit, changesBeforeCommit));
        Assert.IsType<WidgetCreated>(Assert.Single(_events.Events));
        Assert.Equal([typeof(Widget)], Assert.Single(_changes.Saves));
    }

    [Fact]
    public async Task The_event_handlers_and_the_change_notice_run_outside_the_committed_transaction()
    {
        await using var session = _provider.CreateAsyncScope();
        using var bound = Db.UseScope(session.ServiceProvider);

        await Db.Transaction(
            async () => await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: TestContext.Current.CancellationToken),
            IsolationLevel.Serializable,
            TestContext.Current.CancellationToken);

        // What they read — a refetch the notice starts, a handler's own query — opens a connection of its own.
        Assert.Single(_events.Events);
        Assert.Single(_changes.Saves);
        Assert.False(_events.HandledInsideATransaction);
        Assert.False(_changes.ToldInsideATransaction);
    }

    [Fact]
    public async Task A_rollback_announces_nothing()
    {
        await using var session = _provider.CreateAsyncScope();
        using var bound = Db.UseScope(session.ServiceProvider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: TestContext.Current.CancellationToken);
            throw new InvalidOperationException("roll back");
        }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Empty(_events.Events);
        Assert.Empty(_changes.Saves);
        Assert.Equal(0, await Widget.Count(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_delete_of_a_found_aggregate_announces_its_events_only_after_the_commit()
    {
        await using var session = _provider.CreateAsyncScope();
        using var bound = Db.UseScope(session.ServiceProvider);
        var widget = await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: TestContext.Current.CancellationToken);
        var found = (await Widget.Find(widget.Id, cancellationToken: TestContext.Current.CancellationToken))!;
        var eventsBefore = _events.Events.Count;
        var eventsBeforeCommit = -1;

        await Db.Transaction(async () =>
        {
            found.MarkDeleted();
            found.Delete();
            await found.Save(cancellationToken: TestContext.Current.CancellationToken);
            eventsBeforeCommit = _events.Events.Count - eventsBefore;
        }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, eventsBeforeCommit);
        Assert.IsType<WidgetDeleted>(_events.Events[^1]);
        Assert.Equal(0, await Widget.Count(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_delete_of_a_found_aggregate_rolled_back_announces_nothing_and_stamps_nothing()
    {
        await using var session = _provider.CreateAsyncScope();
        using var bound = Db.UseScope(session.ServiceProvider);
        var widget = await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: TestContext.Current.CancellationToken);
        var found = (await Widget.Find(widget.Id, cancellationToken: TestContext.Current.CancellationToken))!;
        var eventsBefore = _events.Events.Count;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            found.MarkDeleted();
            found.Delete();
            await found.Save(cancellationToken: TestContext.Current.CancellationToken);
            throw new InvalidOperationException("roll back");
        }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(eventsBefore, _events.Events.Count);
        Assert.Equal(1, await Widget.Count(TestContext.Current.CancellationToken));
    }

    private sealed class ChangeRecorder : IDataChanges
    {
        public List<Type[]> Saves { get; } = [];

        public bool ToldInsideATransaction { get; private set; }

        public void Saved(IReadOnlyCollection<Type> entityTypes)
        {
            ToldInsideATransaction |= AmbientTransaction.Current is not null;
            Saves.Add([.. entityTypes]);
        }
    }
}
