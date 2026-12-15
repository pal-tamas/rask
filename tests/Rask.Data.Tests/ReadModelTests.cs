using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

// A supplier an order points at by id — never by navigation, which is the whole border.
public sealed class Supplier : Aggregate<Guid>, IUpdatable, ISoftDeletes
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Supplier() { } // EF materialization

    public string Country { get; private set; } = "";

    public static Supplier In(string country) => new() { Country = country };
}

// The courier, to prove a SUFFIX match: PickedUpByCourierId -> Courier.
public sealed class Courier : Aggregate<Guid>, IUpdatable, ISoftDeletes
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Courier() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Courier Named(string name) => new() { Name = name };
}

public sealed record Freight(decimal Amount, string Currency);

public sealed class Consignment : Aggregate<Guid>, ISoftDeletes
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private readonly List<ConsignmentLine> _lines = [];

    private Consignment() { } // EF materialization

    public Guid SupplierId { get; private set; }                 // exact match  -> Supplier
    public Guid? PickedUpByCourierId { get; private set; }        // suffix match -> Courier
    public Guid ExternalRef { get; private set; }                 // no aggregate named External

    public string Reference { get; private set; } = "";
    public Freight Total { get; private set; } = new(0m, "EUR");  // two columns, kept a Freight on the read face

    public IReadOnlyCollection<ConsignmentLine> Lines => _lines;

    public bool IsEmpty => _lines.Count == 0;                     // computed — no column, no read member

    public static Consignment For(Guid supplierId, string reference, decimal amount) =>
        new()
        {
            SupplierId = supplierId,
            ExternalRef = Guid.NewGuid(),
            Reference = reference,
            Total = new Freight(amount, "EUR"),
        };

    public Consignment With(string product, int quantity)
    {
        _lines.Add(ConsignmentLine.Of(product, quantity));
        return this;
    }

    public void PickedUpBy(Guid courierId) => PickedUpByCourierId = courierId;
}

public sealed class ConsignmentLine : Entity<Guid>
{
    private ConsignmentLine() { } // EF materialization

    public string Product { get; private set; } = "";

    public int Quantity { get; private set; }

    internal static ConsignmentLine Of(string product, int quantity) =>
        new() { Product = product, Quantity = quantity };
}

public sealed class ReadModelTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Read_face_returns_the_rows_the_write_side_saved()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");

        database.Context.Add(supplier);
        database.Context.Add(Consignment.For(supplier.Id, "C-1", 120m).With("anvil", 3));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var rows = await Consignment.All;

        var row = Assert.Single(rows);
        Assert.Equal("C-1", row.Reference);
        Assert.Equal(supplier.Id, row.SupplierId);
    }

    [Fact]
    public async Task A_value_object_is_kept_as_itself_and_queried_by_its_members()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");

        database.Context.Add(supplier);
        database.Context.Add(Consignment.For(supplier.Id, "C-1", 120m));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // A Freight, as the aggregate holds it — and the filter on its members still runs in the database rather than
        // over materialised rows.
        var matched = await Consignment
            .Where(c => c.Total.Amount > 100m && c.Total.Currency == "EUR").Count(TestContext.Current.CancellationToken);
        var row = await Consignment.First(TestContext.Current.CancellationToken);

        Assert.Equal(1, matched);
        Assert.Equal(new Freight(120m, "EUR"), row.Total);
    }

    [Fact]
    public async Task An_id_becomes_a_navigation_that_joins_across_aggregates()
    {
        await using var database = await StartAsync();
        var hungarian = Supplier.In("HU");
        var austrian = Supplier.In("AT");

        database.Context.AddRange(hungarian, austrian);
        database.Context.Add(Consignment.For(hungarian.Id, "C-1", 10m));
        database.Context.Add(Consignment.For(austrian.Id, "C-2", 20m));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The write model holds a Guid and nothing else; the join exists only on the read side.
        var references = await Consignment
            .Where(c => c.Supplier.Country == "HU")
            .Select(c => c.Reference);

        Assert.Equal(["C-1"], references);
    }

    [Fact]
    public async Task A_prefixed_id_matches_its_aggregate_by_suffix()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");
        var courier = Courier.Named("ada");
        var consignment = Consignment.For(supplier.Id, "C-1", 10m);
        consignment.PickedUpBy(courier.Id);

        database.Context.AddRange(supplier, courier);
        database.Context.Add(consignment);
        database.Context.Add(Consignment.For(supplier.Id, "C-2", 20m));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var references = await Consignment
            .Where(c => c.PickedUpByCourier!.Name == "ada")
            .Select(c => c.Reference);

        Assert.Equal(["C-1"], references);
    }

    [Fact]
    public async Task Children_are_queryable_from_the_root_and_on_their_own()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");

        database.Context.Add(supplier);
        database.Context.Add(Consignment.For(supplier.Id, "C-1", 10m).With("anvil", 12));
        database.Context.Add(Consignment.For(supplier.Id, "C-2", 20m).With("rope", 2));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var fromRoot = await Consignment
            .Where(c => c.Lines.Any(l => l.Product == "anvil"))
            .Select(c => c.Reference);

        // A part is queryable on its own, and carries the navigation back to its root: reads have no
        // borders, even though the child is only WRITABLE through the aggregate.
        var fromChild = await ConsignmentLine
            .Where(l => l.Quantity > 10 && l.Consignment.Reference == "C-1")
            .Select(l => l.Product);

        Assert.Equal(["C-1"], fromRoot);
        Assert.Equal(["anvil"], fromChild);
    }

    [Fact]
    public async Task An_id_matching_no_aggregate_stays_an_ordinary_column()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");
        var consignment = Consignment.For(supplier.Id, "C-1", 10m);

        database.Context.Add(supplier);
        database.Context.Add(consignment);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var found = await Consignment
            .Where(c => c.ExternalRef == consignment.ExternalRef).Count(TestContext.Current.CancellationToken);

        // No aggregate is named "External", so there is a Guid and no navigation. That the member exists
        // at all is the assertion; a navigation would have made this a join to nowhere.
        Assert.Equal(1, found);
    }

    [Fact]
    public async Task A_soft_deleted_root_is_hidden_from_the_read_face()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");
        var consignment = Consignment.For(supplier.Id, "C-1", 10m);

        database.Context.Add(supplier);
        database.Context.Add(consignment);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        database.Context.Remove(consignment);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, await Consignment.Count(TestContext.Current.CancellationToken));
        Assert.Equal(
            1,
            await Consignment.IgnoreQueryFilters().Count(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Reads_come_back_untracked()
    {
        await using var database = await StartAsync();
        var supplier = Supplier.In("HU");

        database.Context.Add(supplier);
        database.Context.Add(Consignment.For(supplier.Id, "C-1", 10m));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var read = database.OpenRead();
        var row = Assert.Single(await Consignment.All);

        Assert.Empty(read.ChangeTracker.Entries());
        Assert.NotEqual(Guid.Empty, row.Id);

        // Structural, not just true of this query: the escape hatches — QueryAsync, AsQueryable, a read
        // context an app opens itself — inherit it without having to remember AsNoTracking.
        Assert.Equal(QueryTrackingBehavior.NoTracking, read.ChangeTracker.QueryTrackingBehavior);
    }

    [Fact]
    public async Task The_read_face_lands_on_the_write_models_own_columns()
    {
        await using var database = await StartAsync();
        await using var read = database.OpenRead();

        var write = database.Context.Model.FindEntityType(typeof(Consignment))!;
        var face = read.Model.FindEntityType(typeof(ConsignmentRead))!;

        // A column name is only meaningful against a table: the bare GetColumnName() of a complex
        // property is `Amount`, and what both sides must agree on is `Total_Amount`.
        var table = StoreObjectIdentifier.Create(write, StoreObjectType.Table)!.Value;

        Assert.Equal(write.GetTableName(), face.GetTableName());
        Assert.Equal(
            write.FindComplexProperty("Total")!.ComplexType.FindProperty("Amount")!.GetColumnName(table),
            face.FindComplexProperty("Total")!.ComplexType.FindProperty("Amount")!.GetColumnName(table));
        Assert.Equal("total_amount", face.FindComplexProperty("Total")!.ComplexType.FindProperty("Amount")!.GetColumnName(table));
    }

    // A computed property has no column on the write side, so it is not a member of the read face either.
    [Fact]
    public async Task A_computed_property_is_not_on_the_read_face()
    {
        await using var database = await StartAsync();

        Assert.Null(typeof(ConsignmentRead).GetProperty(nameof(Consignment.IsEmpty)));
        Assert.NotNull(typeof(ConsignmentRead).GetProperty(nameof(Consignment.Reference)));
        await Task.CompletedTask;
    }

    // The database is the class's, opened ONCE outside the callback: the callback runs for every context the fixture
    // opens, so a database named inside it would hand each one its own empty database.
    private Task<TestDatabase> StartAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
