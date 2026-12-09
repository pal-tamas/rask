using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK169 and RASK151: a column's size said in Configure belongs in its value object — the quick fix moves it there and
///     deletes the call — unless the columns of one value object are given different sizes, which makes them two values.
/// </summary>
public class FacetIntoValueObjectCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string configure, string extra = "") => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        using Rask.Values;
        namespace Fuel;
        public static class Limits { public const int Name = 100; }
        public sealed record DriverName(string Value) : Text(Value);
        public sealed record Quantity(decimal Value) : Number(Value, Min: 0);
        public sealed record Code(string Value) : Text(Value, Trim: false);
        public sealed record Litres(decimal Value) : Number(Value, Scale: 4);
        public sealed class Delivery : Aggregate<Guid>
        {
            private Delivery() { }
            public DriverName Driver { get; private set; } = null!;
            public Quantity Amount { get; private set; } = null!;
            public Code Chip { get; private set; } = null!;
            public Litres Fuel { get; private set; } = null!;
            public static void Configure(EntityTypeBuilder<Delivery> b)
            {
                {{configure}}
            }
        }
        {{extra}}
        """;

    private static async Task<List<Diagnostic>> Reported(string source) =>
        [.. (await CodeFixHarness.AnalyzerDiagnosticsAsync(new ValueObjectFacetOwnerAnalyzer(), source, Assemblies))
            .Where(static d => d.Id is "RASK169" or "RASK151")];

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new ValueObjectFacetOwnerAnalyzer(), new FacetIntoValueObjectCodeFixProvider(), "RASK169", source, Assemblies);

    [Fact]
    public async Task A_length_said_in_configure_for_a_value_object_that_declares_none_is_RASK169()
    {
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);");

        var reported = await Reported(source);

        var diagnostic = Assert.Single(reported);
        Assert.Equal("RASK169", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("declare MaxLength: 100 in 'DriverName'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK169_fix_moves_the_length_into_the_value_object_and_deletes_the_line()
    {
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed record DriverName(string Value) : Text(Value, MaxLength: 100);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasMaxLength", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("b.Property(x => x.Driver)", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK169_fix_moves_a_precision_and_scale_after_the_positional_value()
    {
        var source = Source("b.Property(x => x.Amount).HasPrecision(18, 4);");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed record Quantity(decimal Value) : Number(Value, Precision: 18, Scale: 4, Min: 0);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasPrecision", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK169_fix_moves_only_the_precision_when_the_value_object_declares_the_scale()
    {
        var source = Source("b.Property(x => x.Fuel).HasPrecision(18, 4);");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed record Litres(decimal Value) : Number(Value, Precision: 18, Scale: 4);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK169_fix_writes_the_constant_the_call_wrote_and_keeps_the_rest_of_the_chain()
    {
        var source = Source("b.Property(x => x.Chip).HasColumnName(\"chip\").HasMaxLength(Limits.Name);");

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed record Code(string Value) : Text(Value, MaxLength: Limits.Name, Trim: false);", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Chip).HasColumnName(\"chip\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_columns_of_one_value_object_at_different_lengths_are_RASK151_and_neither_is_moved()
    {
        var extra = """
            public sealed class Trip : Aggregate<Guid>
            {
                private Trip() { }
                public DriverName Driver { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Trip> b) => b.Property(x => x.Driver).HasMaxLength(200);
            }
            """;
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);", extra);

        var reported = await Reported(source);

        Assert.Equal(2, reported.Count);
        Assert.All(reported, d => Assert.Equal("RASK151", d.Id));
        Assert.Contains(reported, d => d.GetMessage().Contains("'DriverName' is stored as a length of 100 here and as a length of 200 elsewhere", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_column_left_at_the_value_objects_own_size_beside_a_sized_one_is_RASK151()
    {
        var extra = """
            public sealed class Trip : Aggregate<Guid>
            {
                private Trip() { }
                public DriverName Driver { get; private set; } = null!;
            }
            """;
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);", extra);

        var reported = await Reported(source);

        var diagnostic = Assert.Single(reported);
        Assert.Equal("RASK151", diagnostic.Id);
        Assert.Contains("as a length of 100 here and as no length elsewhere", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_columns_given_the_same_length_are_both_moved_by_fix_all()
    {
        var extra = """
            public sealed class Trip : Aggregate<Guid>
            {
                private Trip() { }
                public DriverName Driver { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Trip> b) => b.Property(x => x.Driver).HasMaxLength(100);
            }
            """;
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);", extra);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ValueObjectFacetOwnerAnalyzer(), new FacetIntoValueObjectCodeFixProvider(), "RASK169", source, Assemblies);

        Assert.Contains("public sealed record DriverName(string Value) : Text(Value, MaxLength: 100);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasMaxLength", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.Property(x => x.Chip).HasMaxLength(Limits.Name + 0 * DateTime.Now.Second);")]
    [InlineData("b.Property(x => x.Amount).HasPrecision(18);")]
    [InlineData("b.Property(x => x.Fuel).HasPrecision(18, 2);")]
    public async Task A_size_not_constant_a_precision_alone_or_one_the_value_object_contradicts_is_left_alone(string configure)
    {
        var source = Source(configure);

        var reported = await Reported(source);

        Assert.Empty(reported);
    }

    [Fact]
    public async Task A_length_the_value_object_already_declares_by_a_constant_is_RASK192s_to_delete()
    {
        var source = Source("b.Property(x => x.Driver).HasMaxLength(100);")
            .Replace("Text(Value);", "Text(Value, MaxLength: Limits.Name);", StringComparison.Ordinal);

        var owner = await Reported(source);
        var restated = await CodeFixHarness.AnalyzerDiagnosticsAsync(new ConventionRestatedAnalyzer(), source, Assemblies);

        Assert.Empty(owner);
        Assert.Contains(restated, d => d.Id == "RASK192" && d.GetMessage().Contains("DriverName", StringComparison.Ordinal));
    }
}
