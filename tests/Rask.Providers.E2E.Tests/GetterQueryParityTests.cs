using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>Whether an offtake counts, or was voided.</summary>
public enum OfftakeState
{
    /// <summary>It counts.</summary>
    Normal,

    /// <summary>It was voided.</summary>
    Voided,
}

/// <summary>A number of litres, made of a sum.</summary>
public sealed partial record OfftakeLitres(decimal Value) : Number(Value, Min: 0, Scale: 2);

/// <summary>
///     A draw at a depot, in parts, filed or not, maybe merged into another: the getters a query reads as their bodies.
/// </summary>
public sealed class Offtake : Aggregate<Guid>
{
    private readonly List<OfftakePart> _parts = [];
    private readonly List<OfftakeFiling> _filings = [];

    private Offtake() { } // EF materialization

    public string Depot { get; private set; } = "";

    public int? MergedInto { get; private set; }

    public OfftakeState State { get; private set; }

    public IReadOnlyCollection<OfftakePart> Parts => _parts;

    public IReadOnlyCollection<OfftakeFiling> Filings => _filings;

    /// <summary>Whether it counts: neither merged nor voided.</summary>
    public bool Counts => MergedInto == null && State == OfftakeState.Normal;

    /// <summary>The litres of its parts: a sum made into a value object, zero for none.</summary>
    public OfftakeLitres Litres => new(Parts.Sum(part => part.Litres.Value));

    /// <summary>Whether a filing of it stands.</summary>
    public bool IsFiled => Filings.Any(filing => filing.UnfiledAt == null);

    /// <summary>Whether it counts and has a big part: a getter reading a getter and a child's getter.</summary>
    public bool CountsBig => Counts && Parts.Any(part => part.IsBig);

    /// <summary>The number of the draw it was merged into, plus one: none while it is merged into none.</summary>
    public int? MergeRank => MergedInto + 1;

    internal static Offtake At(string depot, params decimal[] litres)
    {
        var draw = new Offtake { Depot = depot };
        draw._parts.AddRange(litres.Select(OfftakePart.Of));
        return draw;
    }

    internal void Void() => State = OfftakeState.Voided;

    internal void Merge(int into) => MergedInto = into;

    internal void File() => _filings.Add(OfftakeFiling.Now());

    public static void Configure(EntityTypeBuilder<Offtake> builder) =>
        builder.HasIndex(r => r.Depot).IsUnique().Where(r => r.Counts);
}

/// <summary>A part of a draw.</summary>
public sealed class OfftakePart : Entity<Guid>
{
    private OfftakePart() { } // EF materialization

    public OfftakeLitres Litres { get; private set; }

    /// <summary>Whether it is a big part.</summary>
    public bool IsBig => Litres.Value >= 50m;

    internal static OfftakePart Of(decimal litres) => new() { Litres = OfftakeLitres.Create(litres) };
}

/// <summary>When a filing was withdrawn: an instant, as PostgreSQL holds one, never a bare DateTime.</summary>
public sealed partial record OfftakeUnfiledAt(DateTime Value) : Moment(Value);

/// <summary>A filing of a draw, unfiled or not.</summary>
public sealed class OfftakeFiling : Entity<Guid>
{
    private OfftakeFiling() { } // EF materialization

    public OfftakeUnfiledAt? UnfiledAt { get; private set; }

    internal static OfftakeFiling Now() => new();
}

/// <summary>
///     A run that carries a draw's litres away, maybe naming the draw: versioned, with getters over its reference and its
///     version that queries read as their bodies.
/// </summary>
public sealed class OfftakeRun : Aggregate<Guid>
{
    private OfftakeRun() { } // EF materialization

    public string Driver { get; private set; } = "";

    public BelongsTo<Offtake>? Draw { get; private set; }

    /// <summary>Whether it names the draw it carries: a reference compared with null.</summary>
    public bool Drawn => Draw != null;

    /// <summary>Whether a save changed it after it was made: its version moved on from the 1 a new row starts at.</summary>
    public bool Edited => Version != new RowVersion(1);

    /// <summary>Whether it was changed and still names its draw: a getter reading both.</summary>
    public bool EditedFromDraw => Edited && Drawn;

    internal void Rename(string driver) => Driver = driver;

    internal void Detach() => Draw = null;

    internal static OfftakeRun Of(string driver, Offtake? draw) => new() { Driver = driver, Draw = draw };
}

/// <summary>The app's context, holding the draws, their parts and the runs alone: the other aggregates of this assembly are other tests'.</summary>
public sealed class OfftakeDbContext(DbContextOptions<OfftakeDbContext> options) : RaskDbContext(options)
{
    public const string Schema = "rask_getters";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        base.OnModelCreating(modelBuilder);

        foreach (var other in modelBuilder.Model.GetEntityTypes()
                     .Where(static e => !e.IsOwned()
                                        && e.ClrType != typeof(Offtake) && e.ClrType != typeof(OfftakePart) && e.ClrType != typeof(OfftakeFiling)
                                        && e.ClrType != typeof(OfftakeRun))
                     .Select(static e => e.ClrType)
                     .ToList())
        {
            modelBuilder.Ignore(other);
        }
    }
}

/// <summary>
///     An expression-bodied getter in a query is its body, on a real server: in <c>Where</c>, <c>OrderBy</c> and
///     <c>Select</c>, on the entity and on its read face, as a correlated <c>SUM</c> made into a value object (zero for no
///     rows), as an <c>EXISTS</c>, through a nullable, in <c>ExecuteDelete</c> and in a filtered unique index — and never a
///     column.
/// </summary>
public abstract class GetterQueryParityTests(ProviderLeg leg) : ParityTests<OfftakeDbContext>(leg)
{
    private static readonly string[] GetterNames =
        ["counts", "litres", "isfiled", "countsbig", "mergerank", "is_filed", "counts_big", "merge_rank"];

    [Fact]
    public async Task A_getter_of_columns_filters_orders_and_projects_on_the_read_face_and_on_the_entity()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var counted = await Offtake.AsQueryable().Where(r => r.Counts).OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var flagged = await Offtake.AsQueryable().OrderBy(r => r.Depot).Select(r => new { r.Depot, r.Counts }).ToListAsync(Ct);
        var counting = await Offtake.AsQueryable().OrderByDescending(r => r.Counts).ThenBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var notCounted = await db.Set<Offtake>().Where(r => !r.Counts).OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);

        Assert.Equal(["a", "d", "e"], counted);
        Assert.Equal([true, false, false, true, true], flagged.Select(static f => f.Counts));
        Assert.Equal(["a", "d", "e", "b", "c"], counting);
        Assert.Equal(["b", "c"], notCounted);
    }

    [Fact]
    public async Task A_sum_over_the_children_made_into_a_value_object_orders_filters_and_selects_with_zero_for_no_children()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var ascending = await Offtake.AsQueryable().OrderBy(r => r.Litres).ThenBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var descending = await Offtake.AsQueryable().OrderByDescending(r => r.Litres).Select(r => r.Depot).ToListAsync(Ct);
        var over = await Offtake.AsQueryable().Where(r => r.Litres.Value > 35m).OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var none = await db.Set<Offtake>().Where(r => r.Litres.Value == 0m).Select(r => r.Depot).ToListAsync(Ct);
        var litres = await Offtake.AsQueryable().OrderBy(r => r.Depot).Select(r => r.Litres).ToListAsync(Ct);

        Assert.Equal(["e", "a", "c", "b", "d"], ascending);
        Assert.Equal(["d", "b", "c", "a", "e"], descending);
        Assert.Equal(["b", "c", "d"], over);
        Assert.Equal(["e"], none);
        Assert.Equal([30m, 40m, 35.5m, 60m, 0m], litres.Select(static l => l.Value));
    }

    [Fact]
    public async Task A_getter_reading_children_is_an_exists_and_a_getter_reading_getters_inlines_them_all()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var filed = await Offtake.AsQueryable().Where(r => r.IsFiled).Select(r => r.Depot).ToListAsync(Ct);
        var unfiled = await Offtake.AsQueryable().Where(r => !r.IsFiled).OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var big = await Offtake.AsQueryable().Where(r => r.CountsBig).Select(r => r.Depot).ToListAsync(Ct);
        var partless = await db.Set<Offtake>().Where(r => !r.Parts.Any()).Select(r => r.Depot).ToListAsync(Ct);
        var nested = await db.Set<Offtake>()
            .Where(r => r.Counts && r.IsFiled && r.Parts.Any(p => p.IsBig))
            .Select(r => r.Depot)
            .ToListAsync(Ct);

        Assert.Equal(["d"], filed);
        Assert.Equal(["a", "b", "c", "e"], unfiled);
        Assert.Equal(["d"], big);
        Assert.Equal(["e"], partless);
        Assert.Equal(["d"], nested);
    }

    [Fact]
    public async Task A_nullable_getter_is_null_where_its_column_is_and_filters_and_selects_as_such()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var ranked = await Offtake.AsQueryable().Where(r => r.MergeRank == 2).Select(r => r.Depot).ToListAsync(Ct);
        var unranked = await Offtake.AsQueryable().Where(r => r.MergeRank == null).OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var ranks = await Offtake.AsQueryable().OrderBy(r => r.Depot).Select(r => r.MergeRank).ToListAsync(Ct);
        var above = await db.Set<Offtake>().Where(r => r.MergeRank > 1).Select(r => r.Depot).ToListAsync(Ct);

        Assert.Equal(["c"], ranked);
        Assert.Equal(["a", "b", "d", "e"], unranked);
        Assert.Equal([null, null, 2, null, null], ranks);
        Assert.Equal(["c"], above);
    }

    [Fact]
    public async Task A_nullable_getter_ordered_by_whether_it_is_null_puts_the_same_rows_first_on_every_server()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var ranked = await Offtake.AsQueryable().OrderBy(r => r.MergeRank == null).ThenBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        var unranked = await db.Set<Offtake>().OrderByDescending(r => r.MergeRank == null).ThenBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);

        Assert.Equal(["c", "a", "b", "d", "e"], ranked);
        Assert.Equal(["a", "b", "d", "e", "c"], unranked);
    }

    [Fact]
    public async Task A_read_row_computes_its_getters_of_columns_in_memory_to_the_same_answers()
    {
        RequireServer();
        await SeedAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);

        var rows = await Offtake.Where(r => r.Depot == "a" || r.Depot == "c");

        var computed = rows.OrderBy(static r => r.Depot, StringComparer.Ordinal).Select(static r => (r.Depot, r.Counts, r.MergeRank)).ToList();
        Assert.Equal([("a", true, (int?)null), ("c", false, 2)], computed);
    }

    [Fact]
    public async Task A_query_writes_the_getter_s_body_into_the_sql_and_names_no_column_for_it()
    {
        RequireServer();
        await using var db = Open();

        var counted = db.Set<Offtake>().Where(r => r.Counts).ToQueryString();
        var filed = db.Set<Offtake>().Where(r => r.IsFiled && r.Litres.Value > 0m).OrderBy(r => r.Litres).ToQueryString();

        Assert.Contains("IS NULL", counted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Counts", counted, StringComparison.Ordinal);
        Assert.Contains("EXISTS", filed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUM(", filed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ORDER BY", filed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IsFiled", filed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_execute_delete_over_a_sum_getter_deletes_the_rows_whose_sum_is_zero()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();

        var deleted = await db.Set<Offtake>().Where(r => r.Litres.Value == 0m).ExecuteDeleteAsync(Ct);

        var left = await db.Set<Offtake>().OrderBy(r => r.Depot).Select(r => r.Depot).ToListAsync(Ct);
        Assert.Equal(1, deleted);
        Assert.Equal(["a", "b", "c", "d"], left);
    }

    [Fact]
    public async Task No_getter_is_a_column_of_the_table()
    {
        RequireServer();
        await using var db = Open();
        var entity = db.Model.FindEntityType(typeof(Offtake))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, OfftakeDbContext.Schema);

        var columns = (await ColumnsAsync(db, entity.GetTableName()!)).Select(static c => c.ToLowerInvariant()).ToList();

        Assert.Contains(entity.FindProperty(nameof(Offtake.Depot))!.GetColumnName(table)!.ToLowerInvariant(), columns);
        Assert.Contains(entity.FindProperty(nameof(Offtake.MergedInto))!.GetColumnName(table)!.ToLowerInvariant(), columns);
        Assert.All(GetterNames, name => Assert.DoesNotContain(name, columns));
    }

    [Fact]
    public async Task A_filtered_index_reads_the_getter_as_its_body_on_the_server()
    {
        RequireServer();
        await using var db = Open();
        var entity = db.Model.FindEntityType(typeof(Offtake))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, OfftakeDbContext.Schema);
        var index = entity.GetIndexes().Single(static i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(Offtake.Depot));
        var merged = entity.FindProperty(nameof(Offtake.MergedInto))!.GetColumnName(table)!;
        var state = entity.FindProperty(nameof(Offtake.State))!.GetColumnName(table)!;

        var stored = await IndexFilterAsync(db, entity.GetTableName()!);

        Assert.True(index.IsUnique);
        Assert.Contains("IS NULL", index.GetFilter()!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("IS NULL", stored, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(merged, stored, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(state, stored, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_unique_index_filtered_by_a_getter_refuses_a_second_row_that_counts_and_lets_the_others_in()
    {
        RequireServer();
        await SeedAsync();

        await using (var voided = Open())
        {
            var another = Offtake.At("a", 5m);
            another.Void();
            voided.Add(another);
            await voided.SaveChangesAsync(Ct);
        }

        await using (var behindVoided = Open())
        {
            behindVoided.Add(Offtake.At("b", 5m));
            await behindVoided.SaveChangesAsync(Ct);
        }

        await using var second = Open();
        second.Add(Offtake.At("a", 5m));
        var refused = await Record.ExceptionAsync(() => second.SaveChangesAsync(Ct));

        // An index kept as EF Core's own is refused under its fields, the provider's error inside (UniqueViolation).
        Assert.IsAssignableFrom<DbUpdateException>(Assert.IsAssignableFrom<UnprocessableContent>(refused).InnerException);
        await using var db = Open();
        Assert.Equal(7, await db.Set<Offtake>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_getter_over_a_reference_and_the_version_reads_as_the_column_and_the_token_on_the_server()
    {
        RequireServer();
        await SeedAsync();
        await SeedRunsAsync();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(OpenRead);
        await using var db = Open();

        var drawn = await OfftakeRun.AsQueryable().Where(r => r.Drawn).OrderBy(r => r.Driver).Select(r => r.Driver).ToListAsync(Ct);
        var loose = await db.Set<OfftakeRun>().Where(r => !r.Drawn).Select(r => r.Driver).ToListAsync(Ct);
        var edited = await OfftakeRun.AsQueryable().Where(r => r.Edited).OrderBy(r => r.Driver).Select(r => r.Driver).ToListAsync(Ct);
        var both = await db.Set<OfftakeRun>().Where(r => r.EditedFromDraw).Select(r => r.Driver).ToListAsync(Ct);
        var ordered = await OfftakeRun.AsQueryable().OrderByDescending(r => r.Edited).ThenBy(r => r.Driver).Select(r => r.Driver).ToListAsync(Ct);
        var versions = await OfftakeRun.AsQueryable().OrderBy(r => r.Driver).Select(r => new { r.Driver, r.Version, r.Edited, r.Drawn }).ToListAsync(Ct);

        Assert.Equal(["ann-marie", "cid"], drawn);
        Assert.Equal(["bob-ross"], loose);
        Assert.Equal(["ann-marie", "bob-ross"], edited);
        Assert.Equal(["ann-marie"], both);
        Assert.Equal(["ann-marie", "bob-ross", "cid"], ordered);
        Assert.Equal(
            [("ann-marie", 2, true, true), ("bob-ross", 3, true, false), ("cid", 1, false, true)],
            versions.Select(static v => (v.Driver, v.Version.Value, v.Edited, v.Drawn)));
    }

    // ann and cid name draw a; bob named it, then was renamed and let go of it. ann was renamed once.
    private async Task SeedRunsAsync()
    {
        await using (var db = Open())
        {
            var draw = await db.Set<Offtake>().SingleAsync(static r => r.Depot == "a", Ct);
            db.AddRange(OfftakeRun.Of("ann", draw), OfftakeRun.Of("bob", draw), OfftakeRun.Of("cid", draw));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = Open())
        {
            (await db.Set<OfftakeRun>().SingleAsync(static r => r.Driver == "ann", Ct)).Rename("ann-marie");
            (await db.Set<OfftakeRun>().SingleAsync(static r => r.Driver == "bob", Ct)).Rename("bob-ross");
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = Open())
        {
            (await db.Set<OfftakeRun>().SingleAsync(static r => r.Driver == "bob-ross", Ct)).Detach();
            await db.SaveChangesAsync(Ct);
        }
    }

    private protected override OfftakeDbContext Open() => Leg.Open<OfftakeDbContext>(o => new OfftakeDbContext(o));

    private RaskReadDbContext OpenRead() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o));

    // a: counts, 30 litres in two parts. b: voided, 40. c: merged into 1, 35.5. d: counts, filed, 60 in one big part.
    // e: counts, no parts and no filing at all.
    private async Task SeedAsync()
    {
        var voided = Offtake.At("b", 40m);
        voided.Void();
        var merged = Offtake.At("c", 20m, 15.5m);
        merged.Merge(1);
        var filed = Offtake.At("d", 60m);
        filed.File();

        await using var db = Open();
        db.AddRange(Offtake.At("a", 10m, 20m), voided, merged, filed, Offtake.At("e"));
        await db.SaveChangesAsync(Ct);
    }

    private static async Task<List<string>> ColumnsAsync(OfftakeDbContext db, string table) =>
        db.Database.ProviderName!.Contains("Npgsql", StringComparison.Ordinal)
            ? await db.Database
                .SqlQuery<string>($"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = {OfftakeDbContext.Schema} AND table_name = {table}")
                .ToListAsync(Ct)
            : await db.Database
                .SqlQuery<string>($"SELECT COLUMN_NAME AS [Value] FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = {OfftakeDbContext.Schema} AND TABLE_NAME = {table}")
                .ToListAsync(Ct);

    private static async Task<string> IndexFilterAsync(OfftakeDbContext db, string table)
    {
        if (db.Database.ProviderName!.Contains("Npgsql", StringComparison.Ordinal))
        {
            return Assert.Single(await db.Database
                .SqlQuery<string>($"SELECT indexdef AS \"Value\" FROM pg_indexes WHERE schemaname = {OfftakeDbContext.Schema} AND tablename = {table} AND indexdef LIKE '%WHERE%'")
                .ToListAsync(Ct));
        }

        var qualified = $"[{OfftakeDbContext.Schema}].[{table}]";
        return Assert.Single(await db.Database
            .SqlQuery<string>($"SELECT filter_definition AS [Value] FROM sys.indexes WHERE object_id = OBJECT_ID({qualified}) AND filter_definition IS NOT NULL")
            .ToListAsync(Ct));
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerGetterQueryParityTests() : GetterQueryParityTests(ProviderLeg.SqlServer("rask_e2e_getters"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresGetterQueryParityTests() : GetterQueryParityTests(ProviderLeg.Postgres(OfftakeDbContext.Schema));
