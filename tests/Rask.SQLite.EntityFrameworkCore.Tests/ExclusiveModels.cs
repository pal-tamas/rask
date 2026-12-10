using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

// The range every model holds: a value object of its own two columns (period_from, period_to), as a Range is.
internal sealed record Stretch(long From, long? To);

internal static class ExclusiveRule
{
    // What the generated model does for an `IExclusive<…>` range: map the range's own columns, then declare the rule over
    // the named key properties of the row (no tenant, no aggregate). A plain DbContext has no generator to do it.
    internal static EntityTypeBuilder<T> ExclusivePeriod<T>(this EntityTypeBuilder<T> entity, params string[] keys)
        where T : class
    {
        entity.ComplexProperty<Stretch>("Period");
        ExclusiveRanges.Declare(entity, "Period", tenant: false, by: [], values: keys, rows: null, condition: null);
        return entity;
    }
}

// Test models for RaskSqliteExclusiveTests. EF caches a built model per (context type, options), so each
// model variant needs its own context type — two instances of one type would silently share a cached model.
internal sealed class Booking
{
    public int Id { get; set; }

    public int RoomId { get; set; }

    public Stretch Period { get; set; } = null!;

    public string? Note { get; set; }

    public int Building { get; set; }
}

// Exclusive ranges are resolved by Rask's conventions, which a RaskDbContext applies by itself.
internal abstract class RuledContext(DbContextOptions options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);
}

internal class BookingContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Booking>().ExclusivePeriod(nameof(Booking.RoomId));
}

// The bookings table, named as the ruled ones are, with no rule at all — the "before" of adding one, and the "after" of removing it (#1113).
// The range is still a value object of its own columns, so only the rule differs.
internal sealed class UnruledBookingContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Booking>().ComplexProperty(x => x.Period);
}

// The same rule over the building: every room of it shares one calendar, so the index's columns change.
internal sealed class UnpartitionedBookingContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Booking>().ExclusivePeriod(nameof(Booking.Building));
}

// Same table, but Note becomes required — a change SQLite cannot apply in place, so EF rebuilds the table.
internal sealed class RebuiltBookingContext(DbContextOptions options) : BookingContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Booking>().Property(x => x.Note).IsRequired().HasDefaultValue(string.Empty);
    }
}

internal sealed class Slot
{
    public int Id { get; set; }

    public int Lane { get; set; }

    public Stretch Period { get; set; } = null!;
}

internal sealed class SlotContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Slot> Slots => Set<Slot>();
}

internal sealed class RenamedColumnContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Slot> Slots => Set<Slot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var slot = modelBuilder.Entity<Slot>();
        slot.ComplexProperty(x => x.Period, period =>
        {
            period.Property(x => x.From).HasColumnName("from");
            period.Property(x => x.To).HasColumnName("to");
        });
        ExclusiveRanges.Declare(slot, "Period", tenant: false, by: [], values: [nameof(Slot.Lane)], rows: null, condition: null);
    }
}

internal sealed class Lease : Aggregate<int>, IHasTimestamps, IVersioned, ISoftDeletes
{
    public int AssetId { get; private set; }

    public Stretch Period { get; private set; } = null!;

    public static Lease For(int id, int assetId, long startsAt, long endsAt) =>
        new() { Id = id, AssetId = assetId, Period = new Stretch(startsAt, endsAt) };
}

internal sealed class LeaseContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Lease> Leases => Set<Lease>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Lease>().ExclusivePeriod(nameof(Lease.AssetId));

        modelBuilder.ApplyRaskConventions();
    }
}

// The default aggregate: hard delete, so DeletedAt is ignored and the rule has nothing to filter on (#1131).
internal sealed class Reservation : Aggregate<int>, IHasTimestamps, IVersioned, IDeletable
{
    public int DeskId { get; private set; }

    public Stretch Period { get; private set; } = null!;

    public static Reservation For(int id, int deskId, long startsAt, long endsAt) =>
        new() { Id = id, DeskId = deskId, Period = new Stretch(startsAt, endsAt) };
}

internal sealed class ReservationContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Reservation>().ExclusivePeriod(nameof(Reservation.DeskId));

        modelBuilder.ApplyRaskConventions();
    }
}

internal sealed class Meeting
{
    // No explicit value on insert: SQLite assigns the rowid.
    public int Id { get; set; }

    public int RoomId { get; set; }

    public Stretch Period { get; set; } = null!;
}

internal sealed class GeneratedKeyContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Meeting> Meetings => Set<Meeting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Meeting>().ExclusivePeriod(nameof(Meeting.RoomId));
}

internal sealed class Shift
{
    public int TenantId { get; set; }

    public string Code { get; set; } = string.Empty;

    public int EmployeeId { get; set; }

    public Stretch Period { get; set; } = null!;
}

internal sealed class CompositeKeyContext(DbContextOptions options) : RuledContext(options)
{
    public DbSet<Shift> Shifts => Set<Shift>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var shift = modelBuilder.Entity<Shift>();
        shift.HasKey(x => new { x.TenantId, x.Code });
        shift.ExclusivePeriod(nameof(Shift.EmployeeId));
    }
}

internal sealed class Note
{
    public int Id { get; set; }

    public string Text { get; set; } = string.Empty;
}

internal sealed class PlainContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<Note> Notes => Set<Note>();
}
