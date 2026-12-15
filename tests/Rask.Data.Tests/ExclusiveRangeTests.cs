using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

public sealed record OverlapSpan(long From, long? To);

// Soft-deletable because it asks to be: its rule holds the live rows only.
public sealed class OverlapLease : Aggregate<int>, IHasTimestamps, IVersioned, IUpdatable, ISoftDeletes
{
    public int AssetId { get; private set; }

    public OverlapSpan Span { get; private set; }
}

// The default aggregate: hard delete, so there is no DeletedAt for the rule to filter on.
public sealed class OverlapDesk : Aggregate<int>, IHasTimestamps, IVersioned, IUpdatable, IDeletable
{
    public int RoomId { get; private set; }

    public OverlapSpan Span { get; private set; }
}

// What an exclusive range (ExclusiveRanges.Declare, which the generated model calls) leaves on the model, resolved to
// columns as the model is finalized: the half every provider's DDL, the save's own check and the refusal's translation read.
public sealed class ExclusiveRangeTests
{
    [Fact]
    public void A_rule_is_carried_as_its_columns_and_the_catalog_s_sentence()
    {
        var model = BuildModel(b => Declare(b.Entity<Booking>(), values: ["RoomId", "Wing"]));

        var rule = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(Booking))!));

        Assert.Equal("xc_bookings_room_id_wing_period_from", rule.Name);
        Assert.Equal(["room_id", "wing"], rule.Keys);
        Assert.Equal(("period_from", "period_to"), (rule.From, rule.To));
        Assert.Equal(("Period.From", "Period.To", "Period"), (rule.FromPath, rule.ToPath, rule.Field));
        Assert.Equal(("This period overlaps another one.", "Period"), (rule.Message, rule.Field));
        Assert.Equal("", rule.Rows);
        Assert.False(rule.Inclusive);
    }

    [Fact]
    public void A_date_range_s_rule_holds_its_last_day()
    {
        var model = BuildModel(b => Declare(b.Entity<DayBooking>(), values: ["RoomId"], range: "Days"));

        var rule = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(DayBooking))!));

        Assert.True(rule.Inclusive);
        Assert.Equal(("Days.From", "Days.To"), (rule.FromPath, rule.ToPath));
        Assert.Equal("<=", rule.Before);
    }

    [Fact]
    public void A_range_held_across_every_row_has_no_key()
    {
        var model = BuildModel(b => Declare(b.Entity<Booking>(), values: []));

        var rule = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(Booking))!));

        Assert.Empty(rule.Keys);
        Assert.Equal("xc_bookings__period_from", rule.Name);
    }

    [Fact]
    public void A_condition_is_written_as_the_provider_s_own_filter()
    {
        System.Linq.Expressions.Expression<Func<Booking, bool>> winged = x => x.Wing != null;
        var model = BuildModel(b => Declare(b.Entity<Booking>(), values: ["RoomId"], rows: winged));

        var rule = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(Booking))!));

        Assert.Equal("\"wing\" IS NOT NULL", rule.Rows);
    }

    [Fact]
    public void A_soft_deleting_aggregate_s_rule_holds_its_live_rows_and_a_hard_deleting_one_s_every_row()
    {
        var model = BuildModel(b =>
        {
            b.Entity<Booking>().ComplexProperty(x => x.Period);
            Declare(b.Entity<OverlapLease>(), values: ["AssetId"], range: "Span");
            Declare(b.Entity<OverlapDesk>(), values: ["RoomId"], range: "Span");
            b.ApplyRaskConventions();
        });

        var lease = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(OverlapLease))!));
        var desk = Assert.Single(NoOverlapRule.Of(model.FindEntityType(typeof(OverlapDesk))!));

        Assert.Equal("\"deleted_at\" IS NULL", lease.Rows);
        Assert.Equal("", desk.Rows);
    }

    [Fact]
    public void The_rules_round_trip_through_the_annotation_s_text()
    {
        NoOverlapRule[] rules =
        [
            new("xc_T_K_F", ["K"], ["Key"], "F", "Span.From", "T", "Span.To", "\"A\" = 'x|y'", "No, \"quoted\".", "Span"),
            new("xc_T_K_D", ["K"], ["Key"], "D", "Days.From", "E", "Days.To", "", "Overlaps.", "Days", Inclusive: true),
        ];

        var read = NoOverlapRule.Parse(NoOverlapRule.Write(rules));

        Assert.Equal(rules, read);
    }

    [Fact]
    public void A_half_open_rule_s_text_says_nothing_of_its_ends_so_an_older_annotation_reads_the_same()
    {
        NoOverlapRule[] rules = [new("xc_T_K_F", ["K"], ["Key"], "F", "Span.From", "T", "Span.To", "", "Overlaps.", "Span")];

        var text = NoOverlapRule.Write(rules);

        Assert.DoesNotContain("inclusive", text, StringComparison.Ordinal);
        Assert.False(Assert.Single(NoOverlapRule.Parse(text)).Inclusive);
    }

    [Fact]
    public void A_range_that_is_no_value_object_of_its_own_columns_is_refused_as_the_model_is_built()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            BuildModel(b => Declare(b.Entity<Booking>(), values: ["RoomId"], range: "RoomId")));

        Assert.Contains("is no Range value object of its own columns", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rule_held_within_the_tenant_on_an_entity_of_no_tenant_is_refused_as_the_model_is_built()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            BuildModel(b => Declare(b.Entity<Booking>(), values: ["RoomId"], tenant: true)));

        Assert.Contains("names the tenant, but the row keeps no tenant column", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_the_row_does_not_name_is_refused_as_the_model_is_built()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            BuildModel(b => Declare(b.Entity<Booking>(), values: [], by: [typeof(OverlapDesk)])));

        Assert.Contains("names OverlapDesk, which the row neither belongs to nor refers to", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entity_that_declares_no_rule_carries_none()
    {
        var model = BuildModel(b => b.Entity<Booking>().ComplexProperty(x => x.Period));

        Assert.Empty(NoOverlapRule.Of(model.FindEntityType(typeof(Booking))!));
    }

    private static void Declare<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity,
        string[] values,
        string range = "Period",
        bool tenant = false,
        Type[]? by = null,
        System.Linq.Expressions.LambdaExpression? rows = null)
        where TEntity : class
    {
        // A range is a value object of its own columns; a scalar named as one is the refusal's case.
        if (entity.Metadata.ClrType.GetProperty(range)?.PropertyType is { } held && (held == typeof(OverlapSpan) || held == typeof(DateRange)))
        {
            var complex = entity.ComplexProperty(range);
            if (held == typeof(DateRange))
            {
                // A DateRange's ends are get-only: mapped by name, as the generated model maps them.
                complex.Property(nameof(DateRange.From));
                complex.Property(nameof(DateRange.To));
            }
        }

        ExclusiveRanges.Declare(entity, range, tenant, by ?? [], values, rows, rows is null ? null : "Winged.When");
    }

    private static IModel BuildModel(Action<ModelBuilder> configure)
    {
        var options = OptionsLayout.LikeAddDbContext<ProbeContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        using var context = new ProbeContext(options, configure);
        return context.Model;
    }

    private sealed class Booking
    {
        public int Id { get; set; }

        public int RoomId { get; set; }

        public string? Wing { get; set; }

        public required OverlapSpan Period { get; set; }
    }

    private sealed class DayBooking
    {
        public int Id { get; set; }

        public int RoomId { get; set; }

        public required DateRange Days { get; set; }
    }

    // Each test builds a one-off model; EF caches one per context type and options otherwise.
    private sealed class ProbeContext(DbContextOptions<ProbeContext> options, Action<ModelBuilder> configure)
        : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
            ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => configure(modelBuilder);

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.ReplaceService<IModelCacheKeyFactory, EachContextItsOwnModel>();
    }
}
