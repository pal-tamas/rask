using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A voucher's number, one of its kind.</summary>
public sealed partial record VoucherNumber(string Value) : Text(Value, MaxLength: 12), Unique;

/// <summary>What a voucher is issued under.</summary>
public sealed class Fare : Aggregate<int>
{
    private Fare() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Fare Named(string name) => new() { Name = name };
}

/// <summary>A line of a file of vouchers.</summary>
public sealed record VoucherLine(string Number, int FareId, IEnumerable<StampRow>? Stamps = null);

/// <summary>A voucher a loader makes many of: its key the store's, its number unique, its fare another row.</summary>
public sealed partial class Voucher : Aggregate<int>
{
    private Voucher() { } // EF materialization

    public VoucherNumber Number { get; private set; }

    public BelongsTo<Fare> Fare { get; private set; }

    public string? Source { get; private set; }

    public HasMany<Stamp> Stamps { get; } = [];

    public static Task<Voucher> Create(VoucherLine l) => Create<Voucher>(l, before: v => v.Source = "file");

    public string? Buyer { get; private set; }

    public void Renumber(VoucherNumber number) => Number = number;

    public void Sell(string buyer)
    {
        Conflict.When(Buyer is not null, "It is sold.");
        Buyer = buyer;
        Raise(new VoucherSold(Number.Value));
    }
}

/// <summary>A voucher was sold.</summary>
public sealed record VoucherSold(string Number) : IEvent;

/// <summary>One stamp on a voucher.</summary>
public sealed class Stamp : Entity<int>
{
    private Stamp() { } // EF materialization

    public string Mark { get; private set; } = "";
}

public sealed class VoucherDbContext(DbContextOptions<VoucherDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_create_many";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Fare>();
        modelBuilder.Entity<Voucher>(b =>
        {
            ValueObjectColumn.Map<VoucherNumber, string>(b.Property(v => v.Number), v => v.Value, new ValueFacets(MaxLength: 12));
            UniqueIndexes.Declare(b, nameof(Voucher.Number), display: null, tenant: false, by: [], rows: null, condition: null);
        });
        modelBuilder.Entity<Stamp>();
        modelBuilder.ApplyRaskConventions(this);
        UniqueIndexes.Apply(modelBuilder);
    }
}

/// <summary>
///     <c>X.Create(rows)</c> on every provider: the ids the store makes go to the right rows whatever order a batch gives
///     them back in, and a row only the database refuses is named — SQL Server and PostgreSQL send many rows in one
///     statement, and their error does not say which one it was.
/// </summary>
public abstract class CreateManyParityTests(ProviderLeg leg) : ParityTests<VoucherDbContext>(leg)
{
    private protected override VoucherDbContext Open() => Leg.Open<VoucherDbContext>(o => new VoucherDbContext(o));

    [Fact]
    public async Task A_thousand_rows_come_back_in_order_each_with_the_id_its_row_was_given()
    {
        RequireServer();
        var fare = await FareAsync();

        var made = await OnTheSurface(() => Voucher.Create(
            Enumerable.Range(0, 1000).Select(i => new VoucherLine($"V-{i}", fare, [new StampRow { Mark = "paid" }, new StampRow { Mark = "seen" }])), Ct));

        await using var db = Open();
        var stored = await db.Set<Voucher>().Include(v => v.Stamps).ToDictionaryAsync(v => v.Id, Ct);
        Assert.Equal(1000, stored.Count);
        Assert.All(made.Index(), item =>
        {
            Assert.Equal($"V-{item.Index}", item.Item.Number.Value);
            Assert.Equal(($"V-{item.Index}", "file", 2), (stored[item.Item.Id].Number.Value, stored[item.Item.Id].Source, stored[item.Item.Id].Stamps.Count));
        });
    }

    [Fact]
    public async Task Every_row_whose_number_is_taken_is_named_and_none_is_saved()
    {
        RequireServer();
        var fare = await FareAsync();
        await OnTheSurface(() => Voucher.Create([new VoucherLine("V-70", fare), new VoucherLine("V-700", fare)], Ct));

        var refused = await OnTheSurface(() => Assert.ThrowsAsync<RowsRefused<VoucherLine>>(
            () => Voucher.Create([.. Enumerable.Range(0, 1000).Select(i => new VoucherLine($"V-{i}", fare)), new VoucherLine("V-5", fare)], Ct)));

        await using var db = Open();
        Assert.Equal([70, 700, 1000], refused.Rows.Select(static r => r.Index));
        Assert.All(refused.Rows, static r => Assert.Equal(["Number"], Assert.Single(r.Refusal.Failures).Fields));
        Assert.Equal(2, await db.Set<Voucher>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_row_that_names_a_row_that_is_not_there_is_named_and_none_is_saved()
    {
        RequireServer();
        var fare = await FareAsync();

        var refused = await OnTheSurface(() => Assert.ThrowsAsync<RowsRefused<VoucherLine>>(
            () => Voucher.Create(Enumerable.Range(0, 200).Select(i => new VoucherLine($"V-{i}", i == 150 ? -1 : fare)), Ct)));

        await using var db = Open();
        var row = Assert.Single(refused.Rows);
        Assert.Equal((150, "V-150"), (row.Index, row.Row.Number));
        Assert.Equal(["[150].Fare"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(0, await db.Set<Voucher>().CountAsync(Ct));
    }

    // SQL Server ends the transaction with the first row it refuses, so no row after that one is tried there.
    [Fact]
    public async Task Every_row_of_a_step_a_database_with_savepoints_refuses_is_named_and_none_is_saved()
    {
        RequireServer();
        var fare = await FareAsync();
        var made = await OnTheSurface(() => Voucher.Create([.. Enumerable.Range(0, 4).Select(i => new VoucherLine($"V-{i}", fare))], Ct));

        var refused = await OnTheSurface(() => Assert.ThrowsAsync<RowsRefused<int>>(
            () => Voucher.Renumber([made[0].Id, made[1].Id, int.MaxValue, made[2].Id], VoucherNumber.Create("V-3"), Ct)));

        await using var db = Open();
        Assert.Equal(db.Database.IsSqlServer() ? [0] : [0, 1, 2, 3], refused.Rows.Select(static r => r.Index));
        Assert.All(refused.Rows.Where(static r => r.Index == 2), static r => Assert.IsAssignableFrom<NotFound>(r.Refusal));
        Assert.All(refused.Rows.Where(static r => r.Index != 2), static r => Assert.Equal(["Number"], Assert.Single(r.Refusal.Failures).Fields));
        Assert.Equal(["V-0", "V-1", "V-2", "V-3"], (await db.Set<Voucher>().ToListAsync(Ct)).Select(static v => v.Number.Value).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_refused_row_of_a_step_leaves_no_other_saved_and_none_of_their_events_goes_out()
    {
        RequireServer();
        using var events = Events.Fake();
        var fare = await FareAsync();
        var made = await OnTheSurface(() => Voucher.Create([.. Enumerable.Range(0, 3).Select(i => new VoucherLine($"V-{i}", fare))], Ct));
        await OnTheSurface(async () =>
        {
            await Voucher.Sell(made[1].Id, "Ann", Ct);
            return true;
        });

        var refused = await OnTheSurface(() => Assert.ThrowsAsync<RowsRefused<int>>(() => Voucher.Sell(made.Select(static v => v.Id), "Bob", Ct)));

        await using var db = Open();
        Assert.Equal(1, Assert.Single(refused.Rows).Index);
        Assert.Equal(["V-1"], (await db.Set<Voucher>().Where(static v => v.Buyer != null).ToListAsync(Ct)).Select(static v => v.Number.Value));
        Assert.Equal(["V-1"], events.Published<VoucherSold>().All.Select(static e => e.Number));
    }

    // One the database refuses ends the transaction itself on SQL Server, so nothing after it could commit there.
    [Fact]
    public async Task A_rules_refusal_caught_inside_a_transaction_leaves_nothing_of_the_call_and_the_rest_commits()
    {
        RequireServer();
        var fare = await FareAsync();

        await OnTheSurface(() => Db.Transaction(async () =>
        {
            await Voucher.Create([new VoucherLine("V-1", fare)], Ct);
            await Assert.ThrowsAsync<RowsRefused<VoucherLine>>(
                () => Voucher.Create([new VoucherLine("V-2", fare), new VoucherLine("far-too-long-a-number", fare), new VoucherLine("V-3", fare)], Ct));
            return await Voucher.Create([new VoucherLine("V-4", fare), new VoucherLine("V-5", fare)], Ct);
        }, cancellationToken: Ct));

        await using var db = Open();
        Assert.Equal(["V-1", "V-4", "V-5"], (await db.Set<Voucher>().ToListAsync(Ct)).Select(static v => v.Number.Value).Order(StringComparer.Ordinal));
    }

    private async Task<int> FareAsync()
    {
        await using var db = Open();
        var fare = Fare.Named("day");
        db.Add(fare);
        await db.SaveChangesAsync(Ct);
        return fare.Id;
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteCreateManyParityTests() : CreateManyParityTests(ProviderLeg.Sqlite("create-many"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCreateManyParityTests() : CreateManyParityTests(ProviderLeg.SqlServer("rask_e2e_create_many"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresCreateManyParityTests() : CreateManyParityTests(ProviderLeg.Postgres(VoucherDbContext.Schema));
