namespace Rask.Generators.Tests;

/// <summary>
///     The builder's <c>NoOverlap(…)</c> is gone, so the old call is the compiler's CS1061; the fix makes the range say
///     <c>IExclusive&lt;…&gt;</c> of itself — its key's types as the type arguments, the tenant first for
///     <c>WithinRootTenant()</c> — and the line goes. A filter or a key the type cannot say gets no fix.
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
    public async Task A_rule_keyed_by_a_value_becomes_the_range_saying_IExclusive_of_its_type_and_the_line_goes()
    {
        var fixed_ = await Fix("b.NoOverlap(x => x.Code, x => x.Period, \"Held then.\");");

        Assert.Matches(@"record HeldPeriod\(DateTime From, DateTime\? To\) : Rask\.Values\.Range\(From, To\), IExclusive<ChipCode>; // when it is held", fixed_);
        Assert.DoesNotContain("NoOverlap", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Note).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"using\s+Rask\.Values;", fixed_);
    }

    [Fact]
    public async Task A_reference_is_its_aggregate_and_WithinRootTenant_puts_the_tenant_first()
    {
        var fixed_ = await Fix("b.NoOverlap(x => new { x.Vehicle, x.Code }, x => x.Period, \"Held then.\").WithinRootTenant();");

        Assert.Contains("IExclusive<Station, Vehicle, ChipCode>", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tenant_column_is_the_tenant()
    {
        var fixed_ = await Fix("b.NoOverlap(x => new { x.TenantId, x.Code }, x => x.Period, \"Held then.\").AcrossTenants(\"no\");");

        Assert.Contains("IExclusive<Station, ChipCode>", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.NoOverlap(x => x.Code, x => x.Period, \"Held then.\").Where(x => x.Note != null);")]
    [InlineData("b.NoOverlap(x => x.Note, x => x.Period, \"Held then.\");")]
    public async Task A_filter_or_a_key_its_type_cannot_say_is_left_to_the_hand(string configure)
    {
        Assert.False(await Offered(configure));
    }
}
