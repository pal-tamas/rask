using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>When a chip is held: from a day, to a day before which it is given back, or open.</summary>
public sealed record HoldPeriod(DateOnly From, DateOnly? To);

/// <summary>A chip held by a driver for a while — an app's rule: a chip is one driver's at a time.</summary>
public sealed class ChipHold
{
    public int Id { get; set; }

    public string Tenant { get; set; } = "";

    public string Code { get; set; } = "";

    public int? DriverId { get; set; }

    public required HoldPeriod Period { get; set; }
}

/// <summary>A room booked by the hour, and a booking with no room is no room's.</summary>
public sealed class RoomBooking
{
    public int Id { get; set; }

    public int? RoomId { get; set; }

    public required RoomHours Period { get; set; }
}

/// <summary>The hours a room is booked: a value object of its own two columns, half-open, an open end unbounded.</summary>
public sealed record RoomHours(int From, int? To);

/// <summary>A room let by whole days: a <c>DateRange</c>, its last day its own, so two lets sharing a day overlap.</summary>
public sealed class RoomLet
{
    public int Id { get; set; }

    public int RoomNo { get; set; }

    public required Rask.Values.DateRange Days { get; set; }
}

public class ExclusiveDbContext : DbContext
{
    public const string Schema = "rask_no_overlap";

    // The strings catalog's plain sentence: what a refusal says when the row it met cannot be named.
    public const string Overlaps = "This period overlaps another one.";

    public ExclusiveDbContext(DbContextOptions<ExclusiveDbContext> options)
        : base(options)
    {
    }

    protected ExclusiveDbContext(DbContextOptions options)
        : base(options)
    {
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsNpgsql())
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<ChipHold>(b =>
        {
            b.Property(h => h.Id).ValueGeneratedNever();
            // What the generated model does for `HoldPeriod : Exclusive, ExclusiveWhen<ChipHold>`.
            b.ComplexProperty(h => h.Period);
            Expression<Func<ChipHold, bool>> held = h => h.DriverId != null;
            ExclusiveRanges.Declare(
                b, nameof(ChipHold.Period), tenant: false, by: [], values: [nameof(ChipHold.Tenant), nameof(ChipHold.Code)], rows: held, condition: "HoldPeriod.When");
        });

        modelBuilder.Entity<RoomBooking>(b =>
        {
            b.Property(r => r.Id).ValueGeneratedNever();
            b.ComplexProperty(r => r.Period);
            ExclusiveRanges.Declare(b, nameof(RoomBooking.Period), tenant: false, by: [], values: [nameof(RoomBooking.RoomId)], rows: null, condition: null);
        });

        modelBuilder.Entity<RoomLet>(b =>
        {
            b.Property(r => r.Id).ValueGeneratedNever();
            b.ComplexProperty(r => r.Days, days =>
            {
                ValueObjectColumn.Held(days.Property(d => d.From), "DaysFrom");
                ValueObjectColumn.Held(days.Property(d => d.To), "DaysTo");
            });
            ExclusiveRanges.Declare(b, nameof(RoomLet.Days), tenant: false, by: [], values: [nameof(RoomLet.RoomNo)], rows: null, condition: null);
        });
    }
}

/// <summary>
///     The same tables, through a context that takes more than its options: none can be made again to ask which row a
///     refused save met, so its refusals keep the plain sentence — what a save that lost a race to another says too.
/// </summary>
public sealed class OnceOnlyExclusiveDbContext(DbContextOptions<OnceOnlyExclusiveDbContext> options, string purpose) : ExclusiveDbContext(options)
{
    public string Purpose { get; } = purpose;
}

/// <summary>
///     An exclusive range (<c>Exclusive</c>) on each provider, written once: the same rows are refused everywhere — half-open, an open end
///     unbounded, a null key and an empty range conflicting with nothing, the key compared as the app's text order says —
///     under the range's field, naming the row it met (its title, its period) once the database refused the save, and in
///     the plain sentence only when that row cannot be asked for (a write no save made, a context that cannot be made again).
/// </summary>
public abstract class ExclusiveParityTests(ProviderLeg leg) : ParityTests<ExclusiveDbContext>(leg)
{
    private static readonly DateOnly Day = new(2026, 1, 1);

    [Fact]
    public async Task An_overlapping_hold_of_the_same_chip_is_refused_under_its_period()
    {
        RequireServer();
        await Hold(1, "C-1", 1, 0, 5);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Hold(2, "C-1", 2, 3, 7));

        Assert.Equal([Met("Chip hold", Days(0, 5))], refused.Errors["Period"]);
        Assert.Single(refused.Errors);
    }

    [Fact]
    public async Task Holds_that_meet_at_a_day_are_neighbours()
    {
        RequireServer();
        await Hold(1, "C-1", 1, 0, 5);

        await Hold(2, "C-1", 2, 5, 9);
        await Hold(3, "C-1", 3, -3, 0);

        Assert.Equal(3, await Count<ChipHold>());
    }

    [Fact]
    public async Task An_open_hold_overlaps_everything_after_its_start()
    {
        RequireServer();
        await Hold(1, "C-1", 1, 10, null);

        var later = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Hold(2, "C-1", 2, 400, 401));
        var alsoOpen = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Hold(3, "C-1", 3, 0, null));
        await Hold(4, "C-1", 4, 0, 10);

        Assert.Equal([Met("Chip hold", Days(10, null))], later.Errors["Period"]);
        Assert.Equal([Met("Chip hold", Days(10, null))], alsoOpen.Errors["Period"]);
        Assert.EndsWith(" – open-ended.", alsoOpen.Errors["Period"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_date_range_holds_its_last_day_so_a_let_from_it_overlaps_and_one_from_the_next_day_does_not()
    {
        RequireServer();
        await Let(1, room: 7, 1, 10);

        var sharingTheTenth = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Let(2, room: 7, 10, 20));
        var endingOnTheFirst = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Let(3, room: 7, -5, 1));
        await Let(4, room: 7, 11, 20);
        await Let(5, room: 8, 10, 20);

        var first = Format.Value(Rask.Values.DateRange.Create(Day.AddDays(1), Day.AddDays(10)));
        Assert.Equal([Met("Room let", first)], sharingTheTenth.Errors["Days"]);
        Assert.Equal([Met("Room let", first)], endingOnTheFirst.Errors["Days"]);
        Assert.Equal(3, await Count<RoomLet>());
    }

    [Fact]
    public async Task The_key_compares_as_the_app_s_text_order_says_and_another_key_is_no_conflict()
    {
        RequireServer();
        await Hold(1, "árvíz-1", 1, 0, 5);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Hold(2, "ÁRVÍZ-1", 2, 1, 2));
        await Hold(3, "arviz-1", 3, 1, 2);
        await Hold(4, "árvíz-2", 4, 1, 2);
        await Hold(5, "árvíz-1", 5, 1, 2, tenant: "other");

        Assert.Equal(4, await Count<ChipHold>());
    }

    [Fact]
    public async Task A_row_the_rule_s_filter_leaves_out_never_conflicts()
    {
        RequireServer();
        await Hold(1, "C-1", 1, 0, 5);

        await Hold(2, "C-1", driver: null, 1, 4);
        await Hold(3, "C-1", driver: null, 2, 3);

        Assert.Equal(3, await Count<ChipHold>());
    }

    [Fact]
    public async Task A_null_key_part_and_an_empty_range_conflict_with_nothing()
    {
        RequireServer();
        await Book(1, room: null, 0, 10);
        await Book(2, room: null, 2, 8);
        await Book(3, room: 7, 0, 10);

        await Book(4, room: 7, 5, 5);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Book(5, room: 7, 9, 12));

        Assert.Equal([Met("Room booking", "0 – 10")], refused.Errors["Period"]);
        Assert.Equal(4, await Count<RoomBooking>());
    }

    [Fact]
    public async Task A_row_moved_onto_another_is_refused_and_a_row_is_no_conflict_with_itself()
    {
        RequireServer();
        await Book(1, room: 7, 0, 10);
        await Book(2, room: 7, 10, 20);
        await using var db = Open();

        var booking = await db.Set<RoomBooking>().SingleAsync(b => b.Id == 1, Ct);
        booking.Period = new RoomHours(0, 9);
        await db.SaveChangesAsync(Ct);
        booking.Period = new RoomHours(0, 11);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

        Assert.Equal([Met("Room booking", "10 – 20")], refused.Errors["Period"]);
    }

    [Fact]
    public async Task The_database_itself_refuses_a_write_no_save_checked_first()
    {
        RequireServer();
        await Book(1, room: 7, 0, 10);
        await Book(2, room: 7, 10, 20);
        await using var db = Open();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            db.Set<RoomBooking>().Where(b => b.Id == 2).ExecuteUpdateAsync(s => s.SetProperty(b => b.Period.From, 5), Ct));

        Assert.Equal([ExclusiveDbContext.Overlaps], refused.Errors["Period"]);
        Assert.Equal(10, await Open().Set<RoomBooking>().Where(b => b.Id == 2).Select(b => b.Period.From).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_save_whose_context_cannot_be_made_again_is_refused_in_the_plain_sentence()
    {
        RequireServer();
        await Book(1, room: 7, 0, 10);
        await using var db = Leg.Open<OnceOnlyExclusiveDbContext>(o => new OnceOnlyExclusiveDbContext(o, "a test"));
        db.Add(new RoomBooking { Id = 2, RoomId = 7, Period = new RoomHours(5, 15) });

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

        Assert.Equal([ExclusiveDbContext.Overlaps], refused.Errors["Period"]);
        Assert.Equal(1, await Count<RoomBooking>());
    }

    [Fact]
    public async Task Two_new_rows_of_one_save_that_overlap_each_other_name_one_another()
    {
        RequireServer();
        await using var db = Open();
        db.Add(new RoomBooking { Id = 1, RoomId = 7, Period = new RoomHours(0, 10) });
        db.Add(new RoomBooking { Id = 2, RoomId = 7, Period = new RoomHours(5, 15) });

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

        Assert.All(refused.Errors["Period"], said => Assert.StartsWith("This period overlaps Room booking, ", said, StringComparison.Ordinal));
        Assert.Equal(0, await Count<RoomBooking>());
    }

    [Fact]
    public async Task Two_overlapping_saves_at_the_same_moment_never_both_get_through()
    {
        RequireServer();

        for (var round = 0; round < 8; round++)
        {
            var first = Book(100 + (round * 2), room: round, 0, 10);
            var second = Book(101 + (round * 2), room: round, 5, 15);
            var outcomes = await Task.WhenAll(Settled(first), Settled(second));

            Assert.Single(outcomes, static ok => ok);
        }

        Assert.Equal(8, await Count<RoomBooking>());
    }

    private protected override ExclusiveDbContext Open() => Leg.Open<ExclusiveDbContext>(o => new ExclusiveDbContext(o));

    private static async Task<bool> Settled(Task save)
    {
        try
        {
            await save;
            return true;
        }
        catch (Exception refused) when (refused is UnprocessableContent or DbUpdateException or InvalidOperationException)
        {
            // Refused by the rule — or, on SQL Server, chosen as the deadlock's victim: either way not written.
            return false;
        }
    }

    private async Task Hold(int id, string code, int? driver, int from, int? to, string tenant = "t")
    {
        await using var db = Open();
        db.Add(new ChipHold
        {
            Id = id,
            Tenant = tenant,
            Code = code,
            DriverId = driver,
            Period = new HoldPeriod(Day.AddDays(from), to is { } end ? Day.AddDays(end) : null),
        });
        await db.SaveChangesAsync(Ct);
    }

    private async Task Book(int id, int? room, int startsAt, int? endsAt)
    {
        await using var db = Open();
        db.Add(new RoomBooking { Id = id, RoomId = room, Period = new RoomHours(startsAt, endsAt) });
        await db.SaveChangesAsync(Ct);
    }

    // The sentence a refusal says once the row it met is found: that row's title and its period.
    private static string Met(string row, string period) => $"This period overlaps {row}, {period}.";

    private static string Days(int from, int? to) =>
        to is { } end
            ? $"{Format.Day(Day.AddDays(from))} – {Format.Day(Day.AddDays(end))}"
            : $"{Format.Day(Day.AddDays(from))} – open-ended";

    private async Task Let(int id, int room, int from, int to)
    {
        await using var db = Open();
        db.Add(new RoomLet { Id = id, RoomNo = room, Days = Rask.Values.DateRange.Create(Day.AddDays(from), Day.AddDays(to)) });
        await db.SaveChangesAsync(Ct);
    }

    private async Task<int> Count<T>()
        where T : class
    {
        await using var db = Open();
        return await db.Set<T>().CountAsync(Ct);
    }
}

public sealed class SqliteExclusiveParityTests() : ExclusiveParityTests(ProviderLeg.Sqlite("no-overlap"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerExclusiveParityTests() : ExclusiveParityTests(ProviderLeg.SqlServer("rask_e2e_no_overlap"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresExclusiveParityTests() : ExclusiveParityTests(ProviderLeg.Postgres(ExclusiveDbContext.Schema));
