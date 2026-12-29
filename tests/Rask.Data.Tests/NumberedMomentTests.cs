using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>When a pistol was read: a moment, whose own DateTime is protected and whose order is its UTC instant.</summary>
public sealed partial record PistolReadAt(DateTime Value) : Moment(Value);

/// <summary>A fueling numbered at its pistol by its moment — a value object — then its id: an app's <c>Fueling</c> shape.</summary>
public sealed class TimedFueling : Aggregate<Guid>
{
    private TimedFueling() { } // EF materialization

    public string Pistol { get; private set; } = "";

    public PistolReadAt At { get; private set; }

    public int? Sequence { get; private set; }

    public static TimedFueling ReadAt(string pistol, int hour, int minute = 0) =>
        new() { Pistol = pistol, At = PistolReadAt.Create(new DateTime(2026, 12, 7, hour, minute, 0, DateTimeKind.Utc)) };

    public static void Configure(EntityTypeBuilder<TimedFueling> builder) =>
        builder.Numbered(f => f.Sequence, within: f => f.Pistol, by: f => new { f.At, f.Id });
}

/// <summary>
///     <c>b.Numbered(…)</c> ordered by a <see cref="Moment" />: a save numbers the group anew only from the place of the
///     row it writes, compared by the moment's UTC instant — never the pistol's whole history.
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
        TimedFueling[] fuelings = [TimedFueling.ReadAt("a", 8), TimedFueling.ReadAt("a", 9), TimedFueling.ReadAt("a", 10)];
        database.Context.AddRange(fuelings);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await MarkFirstAsync(database.Context);
        var later = TimedFueling.ReadAt("a", 11);

        database.Context.Add(later);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([99, 2, 3, 4], await SequencesAsync([.. fuelings, later]));
    }

    [Fact]
    public async Task An_earlier_moment_saved_later_numbers_from_its_place_and_moves_the_ones_after_it_on()
    {
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        TimedFueling[] fuelings = [TimedFueling.ReadAt("a", 8), TimedFueling.ReadAt("a", 9), TimedFueling.ReadAt("a", 10), TimedFueling.ReadAt("a", 11)];
        database.Context.AddRange(fuelings);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        await MarkFirstAsync(database.Context);
        var earlier = TimedFueling.ReadAt("a", 9, minute: 30);

        database.Context.Add(earlier);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([99, 2, 4, 5, 3], await SequencesAsync([.. fuelings, earlier]));
    }

    // The first row's number written past the numbering: a save that numbered the whole group anew would put it back to 1.
    private static async Task MarkFirstAsync(DbContext context)
    {
        var entity = context.Model.FindEntityType(typeof(TimedFueling))!;
        var sequence = entity.FindProperty(nameof(TimedFueling.Sequence))!.GetColumnName();
        var sql = "UPDATE \"" + entity.GetTableName() + "\" SET \"" + sequence + "\" = 99 WHERE \"" + sequence + "\" = 1";

        var changed = await context.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);

        Assert.Equal(1, changed);
    }

    private static async Task<int?[]> SequencesAsync(IEnumerable<TimedFueling> fuelings)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<TimedFueling>().ToDictionaryAsync(f => f.Id, f => f.Sequence, TestContext.Current.CancellationToken);
        return [.. fuelings.Select(f => stored[f.Id])];
    }
}
