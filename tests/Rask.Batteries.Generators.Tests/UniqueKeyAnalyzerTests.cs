using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK323: a <c>Unique&lt;…&gt;</c> value whose type arguments say no key — a value of several columns, a type that
///     is no tenant or aggregate, an aggregate the row does not name or names twice. RASK324: a <c>UniqueWhen&lt;T&gt;.When</c> no index filter can hold — an
///     <c>||</c>, a method call, a column compared with no constant. RASK327: a conditioned value held by another entity.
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
        public sealed partial record Login(string Value) : Text(Value), UniqueAcrossTenants;
        public sealed partial record GlobalBadge(string Value) : Text(Value), Unique;
        public sealed partial record Stamp(DateTime Value) : Moment(Value);
        public sealed record PumpRecorded(int Number, Stamp At, FileState State, Guid Press) : Unique<Shop>;
        public sealed record NestedKey(SpanKey Inner, int Extra) : Unique<Shop>;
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
    [InlineData("public SpanKey Period { get; private set; }")]
    [InlineData("public PumpRecorded Recorded { get; private set; } = null!;")]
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
    [InlineData("public NestedKey Period { get; private set; } = null!;", "Period", "unique over NestedKey")]
    [InlineData("public GlobalBadge Badge { get; private set; }", "Badge", "say Unique<Shop> for one tenant's rows, or UniqueAcrossTenants")]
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

    private const string Rows = """
        using System;
        using System.Linq.Expressions;
        using Rask.Data;
        using Rask.Values;
        namespace Stock;

        public sealed class Shop : Aggregate<Guid>;

        public sealed class Fueling : Aggregate<Guid>, IBelongsTo<Shop>
        {
            private Fueling() { }
        }

        public sealed class Delivery : Aggregate<Guid>, IBelongsTo<Shop>
        {
            private Delivery() { }
            public HasMany<Share> Shares { get; } = [];
            public HasMany<Claim> Claims { get; } = [];
            public HasMany<Pair> Pairs { get; } = [];
            public HasMany<Lone> Lones { get; } = [];
            public HasMany<Filing> Filings { get; } = [];
        }

        // One share per fueling given, fueling taken and delivery: Fueling written twice, the row's two references in order.
        public sealed class Share : Entity<Guid>, Unique<Fueling, Fueling, Delivery>
        {
            public BelongsTo<Fueling> From { get; private set; }
            public BelongsTo<Fueling> To { get; private set; }
        }

        // One claim per fueling.
        public sealed class Claim : Entity<Guid>, Unique<Fueling>
        {
            public BelongsTo<Fueling> Fueling { get; private set; }
        }

        // Fueling written once, referred to twice: ambiguous.
        public sealed class Pair : Entity<Guid>, Unique<Fueling>
        {
            public BelongsTo<Fueling> First { get; private set; }
            public BelongsTo<Fueling> Second { get; private set; }
        }

        // Unique within nothing.
        public sealed class Lone : Entity<Guid>, Unique;

        // One filing in force per delivery.
        public sealed class Filing : Entity<Guid>, Unique<Delivery>, UniqueWhen<Filing>
        {
            public bool InForce { get; private set; }
            public static Expression<Func<Filing, bool>> When => f => f.InForce;
        }
        """;

    [Fact]
    public async Task An_entity_unique_by_what_it_names_is_RASK323_only_where_that_says_no_key()
    {
        var diagnostics = await Analyzed(Rows);

        Assert.All(diagnostics, static d => Assert.Equal(UniqueKeyAnalyzer.KeyId, d.Id));
        Assert.Equal(["Lone", "Pair"], diagnostics.Select(static d => d.Flagged()).Order(StringComparer.Ordinal));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("refers to Fueling 2 times", StringComparison.Ordinal));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("unique within nothing", StringComparison.Ordinal));
    }
}
