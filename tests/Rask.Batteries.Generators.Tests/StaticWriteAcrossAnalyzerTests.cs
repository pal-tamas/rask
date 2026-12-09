using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK322: a static method of one aggregate writes only that aggregate's type.</summary>
public class StaticWriteAcrossAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string body) =>
        ModelStateAnalyzerHarness.RunAsync(new StaticWriteAcrossAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fuel;
            public sealed class Chip : Aggregate<Guid>
            {
                public string Code { get; private set; } = "";
                public static Chip Made(string code) => new() { Code = code };
                public void Rematch() => Code = Code.Trim();
                public bool IsHeld() => Code.Length > 0;
            }
            public sealed class Fueling : Aggregate<Guid>
            {
                public string Driver { get; private set; } = "";
                public static Fueling Taken(string driver) => new() { Driver = driver };
                public void Rematch() => Driver = Driver.Trim();
                public void Touch(Chip chip) => chip.Rematch();
                {{body}}
            }
            """);

    [Theory]
    [InlineData("public static void Across(Chip chip) => chip.Rematch();", "chip.Rematch()")]
    [InlineData("public static Task Across(string[] codes) => Chip.Import(codes, Chip.Made);", "Chip.Import(codes, Chip.Made)")]
    [InlineData("public static void Across(List<Chip> chips) => chips.ForEach(static c => { });", "chips.ForEach(static c => { })")]
    public async Task A_static_method_of_one_aggregate_that_writes_another_is_a_RASK322_error(string body, string flagged)
    {
        var diagnostics = await Run(body);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(StaticWriteAcrossAnalyzer.Id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Equal(
            "A Fueling static method writes only Fuelings; change a Chip through its own method or an event",
            diagnostic.GetMessage());
    }

    [Theory]
    [InlineData("public static void Own(List<Fueling> fuelings) => fuelings.ForEach(static f => f.Rematch());")]
    [InlineData("public static Task Own(string[] drivers) => Fueling.Import(drivers, Taken);")]
    [InlineData("public static string Read(Chip chip) => chip.IsHeld() ? chip.Code : \"\";")]
    public async Task A_static_method_that_writes_its_own_type_or_reads_another_is_fine(string body)
    {
        var diagnostics = await Run(body);

        Assert.Empty(diagnostics);
    }
}
