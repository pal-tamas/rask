using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK303: a <c>Configure</c> line an attribute on the member says — <c>[Unique]</c>, <c>[Default]</c>, <c>[InUse]</c>,
///     <c>[Missing]</c> — and silence wherever the line says more than the attribute would.
/// </summary>
public sealed class MemberAttributeAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure, string tankMembers = "") =>
        ModelStateAnalyzerHarness.RunAsync(new MemberAttributeAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fuel;
            public static class TankTexts
            {
                public const string NameTaken = "A tank of this name is there already.";
            }
            public sealed record Limit(int Value)
            {
                public static Limit Create(int value) => new(value);

                public static implicit operator Limit(int value) => new(value);
            }
            public sealed record Range(int From, int To);
            public enum Kind { Open, Closed }
            public sealed class Station : Aggregate<Guid>
            {
                private Station() { }
                public string Name { get; private set; } = "";
                public string Code { get; private set; } = "";
                public Range Hours { get; private set; } = null!;
            }
            public sealed class Tank : Aggregate<Guid>, IBelongsTo<Station>
            {
                private Tank() { }
                public Guid TenantId { get; private set; }
                public string Name { get; private set; } = "";
                public string Code { get; private set; } = "";
                public Limit Limit { get; private set; } = null!;
                public decimal Price { get; private set; }
                public Kind Kind { get; private set; }
                public BelongsTo<Station>? Station { get; private set; }
                {{tankMembers}}
                public static void Configure(EntityTypeBuilder<Tank> b)
                {
                    {{configure}}
                }
            }
            public static class StationConfiguration
            {
                public static void Configure(EntityTypeBuilder<Station> b) => b.ToTable("stations");
            }
            """);

    [Theory]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique(TankTexts.NameTaken);", "Unique(TankTexts.NameTaken)", "Name")]
    [InlineData("b.HasIndex(x => new { x.Code, x.TenantId }).IsUnique(\"Taken.\");", "Unique(\"Taken.\")", "Code")]
    [InlineData("b.Default(x => x.Limit, 10000);", "Default(10000)", "Limit")]
    [InlineData("b.Default(x => x.Limit, Limit.Create(500));", "Default(500)", "Limit")]
    [InlineData("b.Default(x => x.Price, 2.5m);", "Default(2.5)", "Price")]
    [InlineData("b.Default(x => x.Kind, Kind.Closed);", "Default(Kind.Closed)", "Kind")]
    [InlineData("b.WhenReferenced(\"The tank is in use.\");", "InUse(\"The tank is in use.\")", "Tank")]
    [InlineData("b.WhenMissing(\"No such tank.\");", "Missing(\"No such tank.\")", "Tank")]
    [InlineData("b.Reference(x => x.Station).WhenMissing(\"No such station.\");", "Missing(\"No such station.\")", "Station")]
    public async Task A_line_an_attribute_says_is_RASK303(string configure, string attribute, string holder)
    {
        var diagnostics = await Analyzed(configure);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK303", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(attribute, diagnostic.Properties[MemberAttributeAnalyzer.AttributeProperty]);
        Assert.EndsWith(" on " + holder + ": write the attribute and delete the line", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();")]
    [InlineData("b.HasIndex(x => x.Name).IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(x => new { x.Name, x.Code, x.TenantId }).IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique(\"Taken.\").HasDatabaseName(\"tank_name_key\");")]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }).HasDatabaseName(\"tank_name_key\").IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }, \"tank_name_key\").IsUnique(\"Taken.\");")]
    [InlineData("b.Default(x => x.Limit, 10000).HasColumnName(\"limit\");")]
    [InlineData("b.StoredDefault(x => x.Limit, 0);")]
    [InlineData("b.Reference(x => x.Station).OnDelete(DeleteBehavior.NoAction).WhenMissing(\"No such station.\");")]
    [InlineData("b.WhenReferenced(Said());")]
    public async Task A_line_that_says_more_than_the_attribute_is_left_alone(string configure)
    {
        var tankMembers = "private static string Said() => \"In use.\";";

        var diagnostics = await Analyzed(configure, tankMembers);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_member_that_already_carries_the_attribute_is_left_alone()
    {
        var configure = "b.Default(x => x.Count, 3);";

        var diagnostics = await Analyzed(configure, "[Default(3)] public int Count { get; private set; }");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_line_of_an_arrow_bodied_configure_is_left_alone()
    {
        var source = """
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fuel;
            public sealed class Norm : Aggregate<Guid>
            {
                private Norm() { }
                public string Name { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Norm> b) => b.HasIndex(x => x.Name).IsUnique("Taken.");
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new MemberAttributeAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_unique_statement_over_one_member_of_an_aggregate_with_no_tenant_is_RASK303()
    {
        var source = """
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fuel;
            public sealed class Norm : Aggregate<Guid>
            {
                private Norm() { }
                public string Name { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Norm> b)
                {
                    b.HasIndex(x => x.Name).IsUnique("Taken.");
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new MemberAttributeAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Unique(\"Taken.\")", diagnostic.Properties[MemberAttributeAnalyzer.AttributeProperty]);
    }
}
