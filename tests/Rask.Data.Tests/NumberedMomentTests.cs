using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>When a shelf was read: a moment, whose own DateTime is protected and whose order is its UTC instant.</summary>
public sealed partial record ShelfReadAt(DateTime Value) : Moment(Value);

/// <summary>A parcel numbered at its shelf by its moment — a value object — then its id: an app's <c>Parcel</c> shape.</summary>
public sealed class TimedParcel : Aggregate<Guid>
{
    private TimedParcel() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public ShelfReadAt At { get; private set; }

    public int? Sequence { get; private set; }

    public static TimedParcel ReadAt(string shelf, int hour, int minute = 0) =>
        new() { Shelf = shelf, At = ShelfReadAt.Create(new DateTime(2026, 12, 7, hour, minute, 0, DateTimeKind.Utc)) };

    public static void Configure(EntityTypeBuilder<TimedParcel> builder) =>
        builder.Numbered(f => f.Sequence, within: f => f.Shelf, by: f => new { f.At, f.Id });
}

/// <summary>
///     <c>b.Numbered(…)</c> ordered by a <see cref="Moment" />: a save numbers the group anew only from the place of the
///     row it writes, compared by the moment's UTC instant — never the shelf's whole history.
/// </summary>
public sealed class NumberedMomentTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_later_moment_saved_numbers_only_from_its_own_place()
    {
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        TimedParcel[] parcels = [TimedParcel.ReadAt("a", 8), TimedParcel.ReadAt("a", 9), TimedParcel.ReadAt("a", 10)];
        database.Context.AddRange(parcels);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await MarkFirstAsync(database.Context);
        var later = TimedParcel.ReadAt("a", 11);

        database.Context.Add(later);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([99, 2, 3, 4], await SequencesAsync([.. parcels, later]));
    }

    [Fact]
    public async Task An_earlier_moment_saved_later_numbers_from_its_place_and_moves_the_ones_after_it_on()
    {
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        TimedParcel[] parcels = [TimedParcel.ReadAt("a", 8), TimedParcel.ReadAt("a", 9), TimedParcel.ReadAt("a", 10), TimedParcel.ReadAt("a", 11)];
        database.Context.AddRange(parcels);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await MarkFirstAsync(database.Context);
        var earlier = TimedParcel.ReadAt("a", 9, minute: 30);

        database.Context.Add(earlier);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([99, 2, 4, 5, 3], await SequencesAsync([.. parcels, earlier]));
    }

    // The first row's number written past the numbering: a save that numbered the whole group anew would put it back to 1.
    private static async Task MarkFirstAsync(DbContext context)
    {
        var entity = context.Model.FindEntityType(typeof(TimedParcel))!;
        var sequence = entity.FindProperty(nameof(TimedParcel.Sequence))!.GetColumnName();
        var sql = "UPDATE \"" + entity.GetTableName() + "\" SET \"" + sequence + "\" = 99 WHERE \"" + sequence + "\" = 1";

        var changed = await context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        Assert.Equal(1, changed);
    }

    private static async Task<int?[]> SequencesAsync(IEnumerable<TimedParcel> parcels)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<TimedParcel>().ToDictionaryAsync(f => f.Id, f => f.Sequence, TestContext.Current.CancellationToken);
        return [.. parcels.Select(f => stored[f.Id])];
    }
}
