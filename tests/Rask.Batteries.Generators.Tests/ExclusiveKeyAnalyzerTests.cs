using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK323 on an <c>Exclusive&lt;…&gt;</c> range: a value that is no range, a type argument the row neither belongs to,
///     names nor holds in one property. RASK324 and RASK327 on its <c>ExclusiveWhen&lt;T&gt;.When</c>, as on a unique value's.
/// </summary>
public sealed class ExclusiveKeyAnalyzerTests
{
    private static string Source(string member, string condition = "c => c.Active") => $$"""
        using System;
        using System.Linq.Expressions;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed partial record ChipCode(string Value) : Text(Value);
        public sealed class Shop : Aggregate<Guid>;
        public sealed class Vehicle : Aggregate<Guid> { public BelongsTo<Shop> Tenant { get; } }
        public sealed class Country : Aggregate<Guid>;

        public sealed partial record HeldPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive<ChipCode, Shop>;
        public sealed partial record VehiclePeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive<Vehicle>;
        public sealed partial record AnyPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive;
        public sealed partial record CountryPeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive<Country>;
        public sealed partial record NotARange(string Value) : Text(Value), Exclusive<Shop>;
        public sealed partial record ActivePeriod(DateTime From, DateTime? To) : Rask.Values.Range(From, To), Exclusive<Shop>, ExclusiveWhen<Chip>
        {
            public static Expression<Func<Chip, bool>> When => {{condition}};
        }

        public sealed class Chip : Aggregate<Guid>
        {
            public BelongsTo<Shop> Tenant { get; }

            private Chip() { }
            public ChipCode Code { get; private set; } = null!;
            public BelongsTo<Vehicle> Vehicle { get; private set; }
            public bool Active { get; private set; }
            {{member}}
        }

        public sealed class Lease : Aggregate<Guid>
        {
            public BelongsTo<Shop> Tenant { get; }

            private Lease() { }
            public ActivePeriod? Period { get; private set; }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new UniqueKeyAnalyzer(), source);

    [Theory]
    [InlineData("public HeldPeriod Period { get; private set; } = null!;")]
    [InlineData("public VehiclePeriod Period { get; private set; } = null!;")]
    [InlineData("public AnyPeriod? Period { get; private set; }")]
    public async Task A_range_keyed_by_the_tenant_a_reference_a_held_value_or_nothing_is_left_alone(string member)
    {
        var diagnostics = await Analyzed(Source(member).Replace("public ActivePeriod? Period { get; private set; }", "", StringComparison.Ordinal));

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("public CountryPeriod Period { get; private set; } = null!;", "Chip neither belongs to nor refers to Country")]
    [InlineData("public NotARange Period { get; private set; } = null!;", "exclusive over NotARange")]
    [InlineData("public HeldPeriod Period { get; private set; } = null!; public ChipCode Spare { get; private set; } = null!;", "holds ChipCode 2 times")]
    public async Task A_range_whose_type_arguments_say_no_key_is_RASK323(string member, string why)
    {
        var diagnostics = await Analyzed(Source(member).Replace("public ActivePeriod? Period { get; private set; }", "", StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.KeyId, diagnostic.Id);
        Assert.Contains(why, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conditioned_range_held_by_another_entity_is_RASK327()
    {
        var diagnostics = await Analyzed(Source(""));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.HolderId, diagnostic.Id);
        Assert.Contains("'Lease.Period' holds ActivePeriod, whose When reads Chip", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_condition_no_filter_can_hold_is_RASK324()
    {
        var diagnostics = await Analyzed(Source("", "c => c.Active || c.Code == null").Replace("public ActivePeriod? Period { get; private set; }", "", StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.ConditionId, diagnostic.Id);
    }
}
