using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK326 quick-fix: <c>f.Vehicle.Id</c> on an optional reference becomes <c>f.Vehicle?.Id</c>.</summary>
public class OptionalReferenceIdCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string body) => $$"""
        using System;
        using Rask.Data;
        namespace Fleet;
        public readonly partial record struct VehicleId(int Value);
        public sealed class Vehicle : Aggregate<VehicleId>;
        public sealed class Fueling : Aggregate<Guid>
        {
            public References<Vehicle>? Vehicle { get; private set; }
        }
        public static class VehicleReferences
        {
            extension(References<Vehicle>? reference)
            {
                public VehicleId Id => (VehicleId)reference!.Value.Key!;
            }
        }
        public static class Reads
        {
        {{body}}
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new OptionalReferenceIdAnalyzer(), new OptionalReferenceIdCodeFixProvider(), "RASK326", source, Assemblies);

    [Fact]
    public async Task The_fix_reads_the_id_with_a_null_conditional_access()
    {
        var source = Source("    public static VehicleId? Id(Fueling f) => f.Vehicle.Id;");

        var fixedSource = await Fix(source);

        Assert.Contains("=> f.Vehicle?.Id;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_carries_the_rest_of_the_chain_into_the_null_conditional_access()
    {
        var source = Source("    public static int? Id(Fueling f) => f.Vehicle.Id.Value;");

        var fixedSource = await Fix(source);

        Assert.Contains("=> f.Vehicle?.Id.Value;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_rewrites_every_read_in_the_document()
    {
        var source = Source("""
                public static VehicleId? One(Fueling f) => f.Vehicle.Id;
                public static VehicleId? Two(Fueling f) => f.Vehicle.Id;
            """);

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new OptionalReferenceIdAnalyzer(), new OptionalReferenceIdCodeFixProvider(), "RASK326", source, Assemblies);

        Assert.Equal(2, fixedSource.Split("f.Vehicle?.Id;").Length - 1);
        Assert.DoesNotContain("f.Vehicle.Id", fixedSource, StringComparison.Ordinal);
    }
}
