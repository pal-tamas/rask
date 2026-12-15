using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data;

namespace Rask.SqlServer.Tests;

/// <summary>The hours a desk is booked: a value object of its own two columns, half-open.</summary>
public sealed record DeskPeriod(long From, long? To);

/// <summary>A desk booked by the hour; a booking without a desk is no desk's.</summary>
public sealed class DeskBooking
{
    public int Id { get; set; }

    public int? DeskId { get; set; }

    public required DeskPeriod Period { get; set; }

    public bool Cancelled { get; set; }
}

public sealed class DeskBookingContext(DbContextOptions<DeskBookingContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // What the generated model does for `DeskPeriod : Exclusive, ExclusiveWhen<DeskBooking>`.
        var booking = modelBuilder.Entity<DeskBooking>();
        booking.ComplexProperty(b => b.Period);
        Expression<Func<DeskBooking, bool>> live = b => !b.Cancelled;
        ExclusiveRanges.Declare(booking, nameof(DeskBooking.Period), tenant: false, by: [], values: [nameof(DeskBooking.DeskId)], rows: live, condition: "DeskPeriod.When");
    }
}

/// <summary>A locker lent by the day, keyed by a site named in a text of no length: nvarchar(max).</summary>
public sealed class LockerLoan
{
    public int Id { get; set; }

    public string Site { get; set; } = "";

    public int LockerNo { get; set; }

    public required LoanPeriod Loan { get; set; }
}

/// <summary>The days a locker is lent: a value object of its own two columns, half-open, an open end unbounded.</summary>
public sealed record LoanPeriod(DateOnly From, DateOnly? To);

public sealed class LockerLoanContext(DbContextOptions<LockerLoanContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var loan = modelBuilder.Entity<LockerLoan>();
        loan.ComplexProperty(l => l.Loan);
        ExclusiveRanges.Declare(
            loan, nameof(LockerLoan.Loan), tenant: false, by: [], values: [nameof(LockerLoan.Site), nameof(LockerLoan.LockerNo)], rows: null, condition: null);
    }
}

/// <summary>A room let by whole days: a <c>DateRange</c>, its last day its own.</summary>
public sealed class RoomLet
{
    public int Id { get; set; }

    public int RoomNo { get; set; }

    public required Rask.Values.DateRange Days { get; set; }
}

public sealed class RoomLetContext(DbContextOptions<RoomLetContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var let = modelBuilder.Entity<RoomLet>();
        let.ComplexProperty(l => l.Days, days =>
        {
            ValueObjectColumn.Held(days.Property(d => d.From), "DaysFrom");
            ValueObjectColumn.Held(days.Property(d => d.To), "DaysTo");
        });
        ExclusiveRanges.Declare(let, nameof(RoomLet.Days), tenant: false, by: [], values: [nameof(RoomLet.RoomNo)], rows: null, condition: null);
    }
}

/// <summary>An exclusive range on SQL Server, as the schema script writes it: an index and a trigger.</summary>
public sealed class ExclusiveScriptTests
{
    [Fact]
    public void The_schema_holds_the_rule_by_an_index_and_a_trigger_that_throws_its_name()
    {
        using var context = new DeskBookingContext(Options());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("CREATE INDEX [ix_desk_bookings_desk_id_period_from] ON [desk_bookings] ([desk_id], [period_from]);", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TRIGGER [tr_desk_bookings_desk_id_period_from] ON [desk_bookings] AFTER INSERT, UPDATE AS", script, StringComparison.Ordinal);
        Assert.Contains("JOIN (SELECT * FROM [desk_bookings] WITH (UPDLOCK, HOLDLOCK) WHERE [cancelled]", script, StringComparison.Ordinal);
        Assert.Contains("AS x ON x.[desk_id] = n.[desk_id]", script, StringComparison.Ordinal);
        Assert.Contains("THROW 51101, N'xc_desk_bookings_desk_id_period_from', 1;", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_trigger_asks_only_a_row_that_is_new_or_whose_key_range_or_rows_changed()
    {
        using var context = new DeskBookingContext(Options());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("LEFT JOIN (SELECT * FROM deleted WHERE [cancelled]", script, StringComparison.Ordinal);
        Assert.Contains("AS o ON o.[id] = n.[id]", script, StringComparison.Ordinal);
        Assert.Contains(
            "AND (o.[id] IS NULL OR NOT EXISTS (SELECT n.[desk_id], n.[period_from], n.[period_to] INTERSECT SELECT o.[desk_id], o.[period_from], o.[period_to]))",
            script, StringComparison.Ordinal);
    }

    [Fact]
    public void A_half_open_range_s_trigger_compares_its_ends_strictly()
    {
        using var context = new DeskBookingContext(Options());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("AND (n.[period_to] IS NULL OR x.[period_from] < n.[period_to]) AND (x.[period_to] IS NULL OR n.[period_from] < x.[period_to]))", script, StringComparison.Ordinal);
    }

    [Fact]
    public void A_date_range_s_trigger_holds_its_last_day_so_ranges_sharing_a_day_overlap()
    {
        using var context = new RoomLetContext(Options<RoomLetContext>());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("AND (n.[days_to] IS NULL OR n.[days_from] <= n.[days_to]) AND (x.[days_to] IS NULL OR x.[days_from] <= x.[days_to])", script, StringComparison.Ordinal);
        Assert.Contains("AND (n.[days_to] IS NULL OR x.[days_from] <= n.[days_to]) AND (x.[days_to] IS NULL OR n.[days_from] <= x.[days_to]))", script, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_of_a_max_type_is_carried_by_the_index_not_keyed_by_it()
    {
        using var context = new LockerLoanContext(Options<LockerLoanContext>());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("[site] nvarchar(max) NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("CREATE INDEX [ix_locker_loans_site_locker_no_loan_from] ON [locker_loans] ([locker_no], [loan_from]) INCLUDE ([site]);", script, StringComparison.Ordinal);
        Assert.Contains("AS x ON x.[site] = n.[site] AND x.[locker_no] = n.[locker_no]", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_tells_EF_Core_the_table_has_a_trigger()
    {
        using var context = new DeskBookingContext(Options());

        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(DeskBooking))!;

        Assert.Equal(["tr_desk_bookings_desk_id_period_from"], entity.GetDeclaredTriggers().Select(static t => t.ModelName));
    }

    private static DbContextOptions<DeskBookingContext> Options() => Options<DeskBookingContext>();

    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>()
            .UseRaskSqlServer(ConfigurationServices.With(new() { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }))
            .Options;
}
