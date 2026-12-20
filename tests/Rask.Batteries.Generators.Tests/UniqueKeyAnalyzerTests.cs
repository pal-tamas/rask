using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK323: a <c>Unique&lt;…&gt;</c> value whose type arguments say no key — a value of several columns, a type that
///     is no tenant or aggregate, an aggregate the row does not name or names twice. RASK324: a <c>UniqueWhen&lt;T&gt;.When</c> no index filter can hold — an
///     <c>||</c>, a method call, a column compared with no constant. RASK327: a conditioned value held by another entity, or a
///     value whose refusal takes another entity's read face.
/// </summary>
public sealed class UniqueKeyAnalyzerTests
{
    private static string Source(string member = "", string condition = "d => d.State == FileState.Waiting") => $$"""
        using System;
        using System.Linq.Expressions;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed partial record DriverName(string Value) : Text(Value), Unique<Shop>;
        public sealed record Span(int From, int To);
        public enum FileState { Waiting, Done }

        public sealed class Shop : Aggregate<Guid>;

        public sealed class Country : Aggregate<Guid>;

        public sealed class Provider : Aggregate<Guid>, IBelongsTo<Shop>
        {
            private Provider() { }
            public string Name { get; private set; } = "";
            public ProviderCode? Code { get; private set; }
        }

        public sealed partial record DriverPlate(string Value) : Text(Value), Unique<Shop>;
        public sealed partial record Login(string Value) : Text(Value), Unique;
        public sealed partial record ProviderBadge(string Value) : Text(Value), Unique<Provider, Shop>;
        public sealed partial record CountryCode(string Value) : Text(Value), Unique<Country>;
        public sealed record SpanKey(int From, int To) : Unique<Shop>;

        public sealed partial record WaitingCode(string Value) : Text(Value), Unique<Shop>, UniqueWhen<Driver>
        {
            public static Expression<Func<Driver, bool>> When => {{condition}};
        }

        public sealed partial record ProviderCode(string Value) : Text(Value), Unique<Shop>, UniqueWhen<Provider>
        {
            public static Expression<Func<Provider, bool>> When => p => p.Name == "x";
        }

        public sealed class DriverRead { public string Name { get; } = ""; }

        public sealed class ProviderRead { public string Name { get; } = ""; }

        public sealed partial record DriverVat(string Value) : Text(Value), Unique<Shop>, UniqueRefused<DriverRead>
        {
            public static string Refused(DriverRead holder) => "Already " + holder.Name + "'s.";
        }

        public sealed partial record ProviderVat(string Value) : Text(Value), Unique<Shop>, UniqueRefused<ProviderRead>
        {
            public static string Refused(ProviderRead holder) => "Already " + holder.Name + "'s.";
        }

        public sealed partial record SpanScoped(string Value) : Text(Value), Unique<Span>;
        public sealed partial record CountryNumber(int Value) : Integer(Value), Unique<Country>;
        public sealed partial record PistolNumber(int Value) : Integer(Value), Unique<Pump>;

        public sealed class Driver : Aggregate<Guid>, IBelongsTo<Shop>
        {
            private Driver() { }
            public BelongsTo<Provider> Provider { get; private set; }
            public FileState State { get; private set; }
            public int Count { get; private set; }
            public int Limit { get; private set; }
            public bool Archived { get; private set; }
            public string Code { get; private set; } = "";
            {{member}}
        }

        public sealed class Pump : Aggregate<Guid>
        {
            public HasMany<Pistol> Pistols { get; } = [];
        }

        public sealed class Pistol : Entity<Guid>
        {
            public PistolNumber Number { get; private set; }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new UniqueKeyAnalyzer(), source);

    [Theory]
    [InlineData("public DriverName Name { get; private set; }")]
    [InlineData("public WaitingCode? Waiting { get; private set; }")]
    [InlineData("public DriverPlate Plate { get; private set; }")]
    [InlineData("public Login? Login { get; private set; }")]
    [InlineData("public ProviderBadge Badge { get; private set; }")]
    [InlineData("public CountryNumber Number { get; private set; } public Guid CountryId { get; private set; }")]
    [InlineData("public DriverVat Vat { get; private set; }")]
    public async Task A_key_of_the_tenant_a_reference_or_nothing_at_all_on_a_property_or_on_its_value_is_left_alone(string member)
    {
        var source = Source(member);

        var diagnostics = await Analyzed(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_childs_number_unique_within_the_parent_that_holds_it_is_left_alone()
    {
        var source = Source();

        var diagnostics = await Analyzed(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("public SpanScoped Badge { get; private set; }", "Badge", "Span is neither the tenant nor an aggregate")]
    [InlineData("public BelongsTo<Provider>? Backup { get; private set; } public ProviderBadge Badge { get; private set; }", "Badge", "refers to Provider 2 times")]
    [InlineData("public SpanKey Period { get; private set; }", "Period", "unique over SpanKey")]
    [InlineData("public CountryCode Badge { get; private set; }", "Badge", "Driver neither belongs to nor refers to Country")]
    public async Task A_type_argument_that_says_no_key_of_the_row_is_RASK323_on_the_property(string member, string flagged, string why)
    {
        var source = Source(member);

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.KeyId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.StartsWith($"'Driver.{flagged}' is ", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(why, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("d => d.State == FileState.Waiting && d.Count > 0")]
    [InlineData("d => !d.Archived")]
    [InlineData("d => d.Code == \"A\" && 3 <= d.Limit")]
    public async Task A_condition_of_columns_compared_with_constants_and_joined_by_and_is_left_alone(string condition)
    {
        var source = Source(condition: condition);

        var diagnostics = await Analyzed(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("d => d.State == FileState.Waiting || d.State == FileState.Done", "d.State == FileState.Waiting || d.State == FileState.Done", "||")]
    [InlineData("d => d.Count > 0 && d.Code.StartsWith(\"A\")", "d.Code.StartsWith(\"A\")", "is not a column compared with a constant")]
    [InlineData("d => d.Count > d.Limit", "d.Count > d.Limit", "does not compare one of the row's columns with a constant")]
    [InlineData("d => d.Count > DateTime.Today.Day", "d.Count > DateTime.Today.Day", "does not compare one of the row's columns with a constant")]
    public async Task A_condition_no_index_filter_holds_is_RASK324_where_it_breaks(string condition, string flagged, string why)
    {
        var source = Source(condition: condition);

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.ConditionId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.StartsWith("The condition of 'WaitingCode' cannot be an index's filter", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(why, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conditioned_value_held_by_another_entity_than_its_condition_reads_is_RASK327_on_the_property()
    {
        var source = Source("public ProviderCode Badge { get; private set; }");

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.HolderId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Badge", diagnostic.Flagged());
        Assert.StartsWith("'Driver.Badge' holds ProviderCode, whose When reads Provider", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conditioned_value_held_only_by_the_entity_its_condition_reads_is_left_alone()
    {
        var source = Source("public WaitingCode Waiting { get; private set; }");

        var diagnostics = await Analyzed(source);

        Assert.DoesNotContain(diagnostics, static d => d.Id == UniqueKeyAnalyzer.HolderId);
        Assert.Empty(diagnostics);
    }

    // Eszaf (2026-12-20): a VAT number's clash names the company holding it, read off the company's read face.
    [Fact]
    public async Task A_value_whose_refusal_takes_another_entitys_read_face_is_RASK327_on_the_property()
    {
        var source = Source("public ProviderVat Vat { get; private set; }");

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(UniqueKeyAnalyzer.HolderId, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Vat", diagnostic.Flagged());
        Assert.Equal(
            "'Driver.Vat' holds ProviderVat, whose Refused takes ProviderRead: the row it clashes with is DriverRead", diagnostic.GetMessage());
    }
}
