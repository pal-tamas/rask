using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.Getters;

namespace Rask.Data.Tests;

/// <summary>
///     An expression-bodied getter in a query is its body: on the read face and on the entity, in a nested lambda, through
///     another getter, as a sum made into a value object and as an EXISTS — and in a filtered index. It is never a column.
/// </summary>
public sealed class QueriedGetterTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_read_face_query_filters_by_a_getter_of_columns()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var counted = await Topup.AsQueryable().Where(r => r.Counts).OrderBy(r => r.Station).Select(r => r.Station).ToListAsync(Token);

        Assert.Equal(["a", "d"], counted);
    }

    [Fact]
    public async Task A_read_face_query_orders_by_a_sum_over_the_children_made_into_a_value_object()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var ordered = await Topup.AsQueryable().OrderByDescending(r => r.Litres).Select(r => r.Station).ToListAsync(Token);
        var over = await Topup.AsQueryable().Where(r => r.Litres.Value > 35m).OrderBy(r => r.Station).Select(r => r.Station).ToListAsync(Token);
        var litres = await Topup.AsQueryable().OrderBy(r => r.Station).Select(r => r.Litres).ToListAsync(Token);

        Assert.Equal(["d", "b", "c", "a"], ordered);
        Assert.Equal(["b", "c", "d"], over);
        Assert.Equal([30m, 40m, 35.5m, 60m], litres.Select(static l => l.Value));
    }

    [Fact]
    public async Task A_getter_reading_children_is_an_exists_and_a_getter_reading_getters_inlines_them_all()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var filed = await Topup.AsQueryable().Where(r => r.IsFiled).Select(r => r.Station).ToListAsync(Token);
        var big = await Topup.AsQueryable().Where(r => r.CountsBig).Select(r => r.Station).ToListAsync(Token);
        var sql = Topup.AsQueryable().Where(r => r.IsFiled && r.Litres.Value > 0m).ToQueryString();

        Assert.Equal(["d"], filed);
        Assert.Equal(["d"], big);
        Assert.Contains("EXISTS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_query_of_the_entity_reads_its_getters_as_their_bodies()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var stations = await database.Context.Set<Topup>()
            .Where(r => r.Counts && r.IsFiled && r.Parts.Any(p => p.IsBig))
            .Select(r => r.Station)
            .ToListAsync(Token);

        Assert.Equal(["d"], stations);
    }

    [Fact]
    public async Task A_read_row_computes_a_getter_of_its_columns_in_memory()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var rows = await Topup.Where(r => r.Station == "a" || r.Station == "b");

        Assert.Equal([true, false], rows.OrderBy(static r => r.Station, StringComparer.Ordinal).Select(static r => r.Counts));
    }

    [Fact]
    public async Task A_filtered_index_reads_the_getter_as_its_body_and_no_getter_is_a_column()
    {
        await using var database = await StartWithRefills();
        using var bound = database.Bind();

        var script = database.Context.Database.GenerateCreateScript();
        var index = script.Split('\n').Single(static l => l.Contains("CREATE INDEX", StringComparison.Ordinal) && l.Contains("station", StringComparison.OrdinalIgnoreCase));
        var refill = database.Context.Model.FindEntityType(typeof(Topup))!;

        Assert.Contains("WHERE", index, StringComparison.Ordinal);
        Assert.Contains("IS NULL", index, StringComparison.Ordinal);
        Assert.Contains("state", index, StringComparison.OrdinalIgnoreCase);
        Assert.Null(refill.FindProperty(nameof(Topup.Counts)));
        Assert.Null(refill.FindComplexProperty(nameof(Topup.Litres)));
        Assert.Null(refill.FindProperty(nameof(Topup.Litres)));
    }

    // a: counts, 30 litres. b: voided, 40. c: merged, 35.5. d: counts, filed, 60 in one big part.
    private async Task<TestDatabase> StartWithRefills()
    {
        var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
        var voided = Topup.At("b", 40m);
        voided.Void();
        var merged = Topup.At("c", 20m, 15.5m);
        merged.Merge(1);
        var filed = Topup.At("d", 60m);
        filed.File();
        database.Context.AddRange(Topup.At("a", 10m, 20m), voided, merged, filed);
        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();
        return database;
    }
}
