using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// A test entity exercising the opt-ins: audit stamps (via the base), delete, and a
// concurrency version — and it raises a domain event when renamed.
public sealed class Widget : Aggregate<Guid>
{
    // Unset until a save stamps them, as Rask's own tables hold theirs: some suites save a widget through a context
    // without Rask's interceptors.
    public global::Rask.Values.Moment CreatedAt { get; } = StampColumn.Unset;
    public global::Rask.Values.Moment UpdatedAt { get; } = StampColumn.Unset;

    private Widget() { } // EF materialization

    public string Name { get; private set; } = "";

    // Reusable queries ("scopes"), declared as docs/data.md#a-reusable-query-a-scope shows: a static on the
    // aggregate returning the ModelQuery that Widget.Where(…) returns. ModelSetTests composes them.
    public static ModelQuery<WidgetRead> Visible => Widget.Where(w => w.Name != "hidden");

    public static ModelQuery<WidgetRead> StartingWith(string prefix) => Widget.Where(w => w.Name.StartsWith(prefix));

    public static Widget Create(string name)
    {
        var widget = new Widget { Name = name };
        widget.Raise(new WidgetCreated(widget.Id));
        return widget;
    }

    public void Rename(string name)
    {
        Name = name;
        Raise(new WidgetRenamed(Id));
    }

    public void MarkDeleted() => Raise(new WidgetDeleted(Id));

    public new void Delete() => base.Delete();
}

public sealed record WidgetCreated(Guid Id) : IEvent;

public sealed record WidgetRenamed(Guid Id) : IEvent;

public sealed record WidgetDeleted(Guid Id) : IEvent;

// Records every published domain event so a test can assert the interceptor fired.
public sealed class EventRecorder
{
    private readonly List<IEvent> _events = [];

    public IReadOnlyList<IEvent> Events
    {
        get
        {
            lock (_events)
            {
                return _events.ToArray();
            }
        }
    }

    /// <summary>Whether any handler ran with a <c>Db.Transaction</c> still in its flow.</summary>
    public bool HandledInsideATransaction { get; private set; }

    public void Add(IEvent e)
    {
        lock (_events)
        {
            _events.Add(e);
            HandledInsideATransaction |= AmbientTransaction.Current is not null;
        }
    }
}

// The recorder is optional: a TestDatabase publishes a saved widget's events as the app does, and a test that starts one
// without registering a recorder is not asking what was handled.
public sealed class WidgetCreatedHandler(EventRecorder? recorder = null) : IEventHandler<WidgetCreated>
{
    public Task Handle(WidgetCreated notification)
    {
        recorder?.Add(notification);
        return Task.CompletedTask;
    }
}

public sealed class WidgetRenamedHandler(EventRecorder? recorder = null) : IEventHandler<WidgetRenamed>
{
    public Task Handle(WidgetRenamed notification)
    {
        recorder?.Add(notification);
        return Task.CompletedTask;
    }
}

public sealed class WidgetDeletedHandler(EventRecorder? recorder = null) : IEventHandler<WidgetDeleted>
{
    public Task Handle(WidgetDeleted notification)
    {
        recorder?.Add(notification);
        return Task.CompletedTask;
    }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
{
    public DbSet<Widget> Widgets => Set<Widget>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Widget>().HasKey(x => x.Id);
        modelBuilder.Entity<Widget>().Property(x => x.Name).IsRequired();
        modelBuilder.ApplyRaskConventions();
    }
}
