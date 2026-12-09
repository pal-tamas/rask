using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

// Integration tests for NoOverlap's SQLite triggers, without Rask's save check or translation in front of them, driven through the same migration path `dotnet ef` uses
// (model differ -> IMigrationsSqlGenerator) against a real SQLite database (in memory).
public sealed class RaskSqliteNoOverlapTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    [Fact]
    public async Task Overlapping_range_is_rejected()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("rask no overlap: xc_bookings_room_id_starts_at", error.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adjacent_ranges_are_allowed_because_the_range_is_half_open()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 200, EndsAt = 300 });

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, await context.Bookings.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(120, 130)] // fully contained
    [InlineData(50, 500)]  // fully enclosing
    [InlineData(100, 200)] // exact duplicate
    [InlineData(150, 250)] // straddles the end
    [InlineData(50, 150)]  // straddles the start
    public async Task Every_shape_of_overlap_is_rejected(long startsAt, long endsAt)
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = startsAt, EndsAt = endsAt });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_rule_is_scoped_to_its_partition()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        context.Bookings.Add(new Booking { Id = 2, RoomId = 2, StartsAt = 100, EndsAt = 200 });

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, await context.Bookings.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_row_does_not_conflict_with_itself_on_update()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        var booking = new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 };
        context.Bookings.Add(booking);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        booking.EndsAt = 400;
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(400, (await context.Bookings.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).EndsAt);
    }

    [Fact]
    public async Task Moving_a_row_onto_a_neighbour_is_rejected()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        var first = new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 };
        context.Bookings.Add(first);
        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 200, EndsAt = 300 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        first.EndsAt = 250;

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_rule_holds_against_writes_that_bypass_the_DbContext()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The constraint lives in the database, so raw SQL is bound by it too.
        var error = await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync(
            """INSERT INTO "bookings" ("id","room_id","starts_at","ends_at","building") VALUES (2,1,150,250,0);""", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(1811, error.SqliteExtendedErrorCode);
    }

    [Fact]
    public async Task A_renamed_column_is_honoured()
    {
        await using var context = Create<RenamedColumnContext>();
        CreateSchema(context);

        // The rule was declared over the properties; the DDL must use the mapped column names.
        Assert.Contains("\"from\"", Ddl(context), StringComparison.Ordinal);

        context.Slots.Add(new Slot { Id = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Slots.Add(new Slot { Id = 2, StartsAt = 150, EndsAt = 250 });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_soft_deleted_row_frees_its_slot()
    {
        await using var context = Create<LeaseContext>();
        CreateSchema(context);

        var lease = Lease.For(1, 1, 100, 200);
        context.Leases.Add(lease);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Entry(lease).Property(Columns.DeletedAt).CurrentValue = Rask.Values.Timestamp.Create(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Leases.Add(Lease.For(2, 1, 100, 200));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, await context.Leases.IgnoreQueryFilters().CountAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_hard_delete_aggregate_gets_the_rule_without_a_DeletedAt_clause()
    {
        // #1131: soft delete is opt-in, so an aggregate no longer means a DeletedAt column. The rule must not
        // name a column the model ignored, or the schema (and every migration) fails to build.
        await using var context = Create<ReservationContext>();
        CreateSchema(context);

        Assert.Equal(2, TriggerCount(context));
        Assert.DoesNotContain(Columns.DeletedAt, Ddl(context), StringComparison.Ordinal);

        context.Reservations.Add(Reservation.For(1, 1, 100, 200));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Reservations.Add(Reservation.For(2, 1, 150, 250));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Adding_the_rule_to_an_existing_table_is_a_migration_of_its_own()
    {
        // #1113: the rule lived only on the entity type, which the differ never compares, so adding it to a
        // table whose columns did not otherwise change was an EMPTY migration and the triggers never existed.
        await using (var before = Create<UnruledBookingContext>())
        {
            CreateSchema(before);
            before.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
            await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var after = Create<BookingContext>();
        Migrate<UnruledBookingContext>(after);

        Assert.Equal(2, TriggerCount(after));
        Assert.Contains("ix_bookings_room_id_starts_at", Ddl(after), StringComparison.Ordinal);

        after.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => after.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_overlap_that_stood_before_the_rule_stands_through_an_update_of_another_column_but_not_of_its_range()
    {
        await using (var before = Create<UnruledBookingContext>())
        {
            CreateSchema(before);
            before.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
            before.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
            await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var after = Create<BookingContext>();
        Migrate<UnruledBookingContext>(after);
        var stood = await after.Bookings.SingleAsync(b => b.Id == 2, TestContext.Current.CancellationToken);

        stood.Note = "checked";
        await after.SaveChangesAsync(TestContext.Current.CancellationToken);
        stood.EndsAt = 260;
        var moved = await Record.ExceptionAsync(() => after.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.IsType<DbUpdateException>(moved);
        Assert.Equal("checked", (await after.Bookings.AsNoTracking().SingleAsync(b => b.Id == 2, TestContext.Current.CancellationToken)).Note);
    }

    [Fact]
    public async Task Removing_the_rule_drops_its_triggers_and_index()
    {
        await using (var before = Create<BookingContext>())
        {
            CreateSchema(before);
        }

        await using var after = Create<UnruledBookingContext>();
        Migrate<BookingContext>(after);

        Assert.Equal(0, TriggerCount(after));
        Assert.DoesNotContain("ix_bookings_room_id_starts_at", Ddl(after), StringComparison.Ordinal);

        after.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        after.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await after.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Changing_the_rule_rebuilds_its_index_over_the_new_columns()
    {
        // `CREATE INDEX IF NOT EXISTS` alone would keep the old index, still keyed by RoomId first.
        await using (var before = Create<BookingContext>())
        {
            CreateSchema(before);
            before.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
            await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var after = Create<UnpartitionedBookingContext>();
        Migrate<BookingContext>(after);

        Assert.DoesNotContain("\"room_id\", \"starts_at\"", Ddl(after), StringComparison.Ordinal);
        Assert.Contains("ON \"bookings\" (\"building\", \"starts_at\")", Ddl(after), StringComparison.Ordinal);

        // Another room, the same hours: now an overlap, because the rule is the building's, not the room's.
        after.Bookings.Add(new Booking { Id = 2, RoomId = 2, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => after.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_constraint_survives_a_migration_that_rebuilds_the_table()
    {
        // SQLite cannot ALTER most things in place: EF rebuilds the table and DROPs the original, taking its
        // triggers with it. The generator must put them back, or the constraint silently disappears.
        await using (var before = Create<BookingContext>())
        {
            CreateSchema(before);
            before.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
            await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var after = Create<RebuiltBookingContext>();
        Migrate<BookingContext>(after);

        Assert.Equal(2, TriggerCount(after));

        after.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => after.SaveChangesAsync(TestContext.Current.CancellationToken));

        after.ChangeTracker.Clear();
        after.Bookings.Add(new Booking { Id = 3, RoomId = 1, StartsAt = 200, EndsAt = 300 });
        await after.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_store_generated_key_is_handled()
    {
        // The key is assigned by SQLite; the AFTER INSERT trigger finds the row by the key it was given.
        await using var context = Create<GeneratedKeyContext>();
        CreateSchema(context);

        context.Meetings.Add(new Meeting { RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.NotEqual(0, (await context.Meetings.SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).Id);

        context.Meetings.Add(new Meeting { RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        context.ChangeTracker.Clear();
        context.Meetings.Add(new Meeting { RoomId = 1, StartsAt = 200, EndsAt = 300 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_composite_primary_key_is_handled()
    {
        await using var context = Create<CompositeKeyContext>();
        CreateSchema(context);

        var shift = new Shift { TenantId = 1, Code = "a", EmployeeId = 7, StartsAt = 100, EndsAt = 200 };
        context.Shifts.Add(shift);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Widening its own range must not collide with itself across a two-column key.
        shift.EndsAt = 300;
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Shifts.Add(new Shift { TenantId = 1, Code = "b", EmployeeId = 7, StartsAt = 250, EndsAt = 400 });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Strict_tables_and_the_range_rule_hold_at_the_same_time()
    {
        // EF Core resolves exactly one IMigrationsSqlGenerator. Registering a strict generator and a
        // range-exclusion generator separately keeps only the last replacement, so one of the two features
        // disappears with nothing failing — this pins that they compose instead.
        await using var context = Create<BookingContext>(strictTables: true);
        CreateSchema(context);

        Assert.Contains("STRICT", Ddl(context), StringComparison.Ordinal);
        Assert.Equal(2, TriggerCount(context));

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // The range rule still bites ...
        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        context.ChangeTracker.Clear();

        // ... and so does strictness, which a non-STRICT table would happily accept.
        var error = await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync(
            """UPDATE "bookings" SET "room_id" = 'lots' WHERE "id" = 1;""", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("cannot store TEXT value in INTEGER column", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_strict_tables_the_range_rule_still_holds()
    {
        await using var context = Create<BookingContext>();
        CreateSchema(context);

        Assert.DoesNotContain("STRICT", Ddl(context), StringComparison.Ordinal);
        Assert.Equal(2, TriggerCount(context));

        context.Bookings.Add(new Booking { Id = 1, RoomId = 1, StartsAt = 100, EndsAt = 200 });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        context.Bookings.Add(new Booking { Id = 2, RoomId = 1, StartsAt = 150, EndsAt = 250 });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_entity_without_the_rule_gets_no_triggers()
    {
        await using var context = Create<PlainContext>();
        CreateSchema(context);

        Assert.Equal(0, TriggerCount(context));

        context.Notes.Add(new Note { Id = 1, Text = "a" });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public void Dispose() => _database.Dispose();

    private TContext Create<TContext>(bool strictTables = false)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>()
            .UseRaskSqliteAt(_database.ConnectionString, o => o.StrictTables = strictTables)
            .Options;

        return (TContext)Activator.CreateInstance(typeof(TContext), options)!;
    }

    private static void CreateSchema(DbContext context) => TestMigrations.Apply(context);

    private void Migrate<TFrom>(DbContext context)
        where TFrom : DbContext
    {
        var options = new DbContextOptionsBuilder<TFrom>().UseRaskSqliteAt(_database.ConnectionString).Options;
        using var from = (TFrom)Activator.CreateInstance(typeof(TFrom), options)!;
        TestMigrations.Apply(context, from);
    }

    private static string Ddl(DbContext context) => TestMigrations.Ddl(context);

    private static int TriggerCount(DbContext context) => TestMigrations.TriggerCount(context);
}
