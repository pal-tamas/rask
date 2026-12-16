using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The builder's <c>NoOverlap(…)</c> is gone, so the old call is the compiler's CS1061; the fix makes the range say
///     <c>Exclusive&lt;…&gt;</c> of itself — its key's types as the type arguments, the tenant last for
///     <c>WithinRootTenant()</c> (a child's its root's) — and the line goes. The two-ends overload gets a range of its own,
///     held in the two columns as Configure names them. A filter, or a key the type cannot say, gets no fix.
/// </summary>
public sealed class NoOverlapCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fuel;
        public sealed partial record ChipCode(string Value) : Rask.Values.Text(Value);
        public sealed partial record HeldPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To); // when it is held
        public sealed partial record SparePeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To);
        public sealed class Station : Aggregate<Guid>
        {
            private Station() { }
        }
        public sealed class Vehicle : Aggregate<Guid>
        {
            private Vehicle() { }
        }
        public sealed class Chip : Aggregate<Guid>, IBelongsTo<Station>
        {
            private Chip() { }
            public Guid? TenantId { get; private set; }
            public ChipCode Code { get; private set; } = null!;
            public BelongsTo<Vehicle> Vehicle { get; private set; }
            public HeldPeriod Period { get; private set; } = null!;
            public SparePeriod Spare { get; private set; } = null!;
            public string Note { get; private set; } = "";
            public string Label { get; private set; } = "";
            public static void Configure(EntityTypeBuilder<Chip> b)
            {
                {{configure}}
                b.Property(x => x.Note).HasMaxLength(9);
            }
        }
        """;

    private static Task<string> Fix(string configure) =>
        CodeFixHarness.ApplyCompilerFixAsync(new NoOverlapCodeFixProvider(), "CS1061", Source(configure), Assemblies);

    private static Task<bool> Offered(string configure) =>
        CodeFixHarness.IsCompilerFixOfferedAsync(new NoOverlapCodeFixProvider(), "CS1061", Source(configure), Assemblies);

    [Fact]
    public async Task A_rule_keyed_by_a_value_becomes_the_range_saying_Exclusive_of_its_type_and_the_line_goes()
    {
        var fixed_ = await Fix("b.NoOverlap(x => x.Code, x => x.Period, \"Held then.\");");

        Assert.Matches(@"record HeldPeriod\(DateTime From, DateTime\? To\) : Rask\.Values\.Range\(From, To\), Exclusive<ChipCode>; // when it is held", fixed_);
        Assert.DoesNotContain("NoOverlap", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Note).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"using\s+Rask\.Values;", fixed_);
    }

    [Fact]
    public async Task A_reference_is_its_aggregate_and_WithinRootTenant_puts_the_tenant_last()
    {
        var fixed_ = await Fix("b.NoOverlap(x => new { x.Vehicle, x.Code }, x => x.Period, \"Held then.\").WithinRootTenant();");

        Assert.Contains("Exclusive<Vehicle, ChipCode, Station>", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rule_with_no_sentence_or_a_held_sentence_is_carried_the_same()
    {
        var bare = await Fix("b.NoOverlap(x => x.Code, x => x.Period).WithinRootTenant();");
        var held = await Fix("b.NoOverlap(x => x.Code, x => x.Period, (Chip held) => \"Held by \" + held.Label).WithinRootTenant();");

        Assert.Contains("Exclusive<ChipCode, Station>", bare, StringComparison.Ordinal);
        Assert.DoesNotContain("NoOverlap", bare, StringComparison.Ordinal);
        Assert.Contains("Exclusive<ChipCode, Station>", held, StringComparison.Ordinal);
        Assert.DoesNotContain("NoOverlap", held, StringComparison.Ordinal);
    }

    // TA's chips: a child keyed by its code, held within its root's tenant —
    // `b.NoOverlap(x => x.ChipCode, x => x.Period).WithinRootTenant()` over a Range-derived period.
    [Fact]
    public async Task A_childs_rule_within_its_roots_tenant_names_the_roots_tenant_last()
    {
        const string source = """
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fuel;
            public sealed class Tenant : Aggregate<Guid>
            {
                private Tenant() { }
            }
            public sealed partial record ChipCode(string Value) : Rask.Values.Text(Value);
            public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To);
            public sealed class Driver : Aggregate<Guid>, IBelongsTo<Tenant>
            {
                private Driver() { }
                public HasMany<DriverChip> Chips { get; } = [];
            }
            public sealed class DriverChip : Entity<Guid>
            {
                private DriverChip() { }
                public ChipCode ChipCode { get; private set; } = null!;
                public ChipPeriod Period { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<DriverChip> b)
                {
                    b.NoOverlap(x => x.ChipCode, x => x.Period).WithinRootTenant();
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyCompilerFixAsync(new NoOverlapCodeFixProvider(), "CS1061", source, Assemblies);

        Assert.Matches(@"record ChipPeriod\(DateTime From, DateTime\? To\) : Rask\.Values\.Range\(From, To\), Exclusive<ChipCode, Tenant>;", fixed_);
        Assert.DoesNotContain("NoOverlap", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_carries_every_rule_of_the_document_and_marks_each_range_once()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixAllAsync(
            new NoOverlapCodeFixProvider(),
            "CS1061",
            Source("""
                b.NoOverlap(x => x.Code, x => x.Period, "Held then.").WithinRootTenant();
                b.NoOverlap(x => x.Code, x => x.Spare, "Spare then.");
                b.NoOverlap(x => x.Note, x => x.Period, "Left to the hand.");
                """),
            Assemblies);

        Assert.Contains("Exclusive<ChipCode, Station>; // when it is held", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"record SparePeriod\(DateTime From, DateTime\? To\) : Rask\.Values\.Range\(From, To\), Exclusive<ChipCode>;", fixed_);
        Assert.Contains("b.NoOverlap(x => x.Note, x => x.Period, \"Left to the hand.\");", fixed_, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(fixed_, @"using\s+Rask\.Values;"));
    }

    [Fact]
    public async Task The_tenant_column_is_the_tenant()
    {
        var fixed_ = await Fix("b.NoOverlap(x => new { x.TenantId, x.Code }, x => x.Period, \"Held then.\").AcrossTenants(\"no\");");

        Assert.Contains("Exclusive<Station, ChipCode>", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.NoOverlap(x => x.Code, x => x.Period, \"Held then.\").Where(x => x.Note != null);")]
    [InlineData("b.NoOverlap(x => x.Note, x => x.Period, \"Held then.\");")]
    [InlineData("b.NoOverlap(x => x.Code, x => x.Period.From, x => x.Period.To, \"Held then.\");")]
    public async Task A_filter_or_a_key_its_type_cannot_say_is_left_to_the_hand(string configure)
    {
        Assert.False(await Offered(configure));
    }

    private static string Booking(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fuel;
        public sealed class Room : Aggregate<Guid>
        {
            private Room() { }
        }
        public sealed class Booking : Aggregate<Guid>
        {
            private Booking() { }
            public BelongsTo<Room> Room { get; private set; }
            public DateTime StartsAt { get; private set; }
            public DateTime? EndsAt { get; private set; }
            public string Note { get; private set; } = "";
            public static void Configure(EntityTypeBuilder<Booking> b)
            {
                {{configure}}
                b.Property(x => x.Note).HasMaxLength(9);
            }
        }
        """;

    [Fact]
    public async Task The_two_ends_overload_becomes_a_range_held_in_the_two_columns_as_they_are_named()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixAsync(new NoOverlapCodeFixProvider(), "CS1061", Booking("""
            b.Property(x => x.StartsAt).HasColumnName("starts_at");
            b.Property(x => x.EndsAt).HasColumnName("ends_at").HasPrecision(3);
            b.NoOverlap(x => x.Room, x => x.StartsAt, x => x.EndsAt, "Booked then.");
            """), Assemblies);

        Assert.Contains("public sealed partial record BookingPeriod(DateTime StartsAt, DateTime? EndsAt) : Range(StartsAt, EndsAt), Exclusive<Room>;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public BookingPeriod Period { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public DateTime StartsAt => Period.StartsAt;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public DateTime? EndsAt => Period.EndsAt;", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.ComplexProperty(x => x.Period, r =>", fixed_, StringComparison.Ordinal);
        Assert.Contains("r.Property(p => p.StartsAt).HasColumnName(\"starts_at\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("r.Property(p => p.EndsAt).HasColumnName(\"ends_at\").HasPrecision(3);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("NoOverlap", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("b.Property(x => x.StartsAt)", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Note).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"using\s+Rask\.Values;", fixed_);
    }

    [Fact]
    public async Task The_two_ends_overload_with_no_sentence_and_the_tenant_within_is_carried_the_same()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixAsync(new NoOverlapCodeFixProvider(), "CS1061", Booking("""
            b.Property(x => x.StartsAt).HasColumnName("startsAt");
            b.Property(x => x.EndsAt).HasColumnName("endsAt");
            b.NoOverlap(x => x.Room, x => x.StartsAt, x => x.EndsAt).AcrossTenants("rooms are shared");
            """), Assemblies);

        Assert.Contains("Range(StartsAt, EndsAt), Exclusive<Room>;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("AcrossTenants", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_two_ends_overload_over_columns_the_naming_rule_names_is_left_to_the_hand()
    {
        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(
            new NoOverlapCodeFixProvider(), "CS1061", Booking("b.NoOverlap(x => x.Room, x => x.StartsAt, x => x.EndsAt, \"Booked then.\");"), Assemblies);

        Assert.False(offered);
    }
}
