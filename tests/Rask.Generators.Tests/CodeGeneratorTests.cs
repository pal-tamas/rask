using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     A fixed set of values declared in code: the generated half it compiles with, RASK317 and RASK318 on a declaration
///     Rask cannot complete, and RASK316 on a query that reads what lives only in the code.
/// </summary>
public class CodeGeneratorTests
{
    private const string Codes = """
                                 using System.ComponentModel.DataAnnotations;
                                 using Rask.Values;

                                 namespace Shop;

                                 public sealed partial record FuelType : Code
                                 {
                                     [Display(Name = "Gázolaj")]
                                     public static readonly FuelType Diesel = new(1, "D");

                                     [Retired]
                                     public static readonly FuelType Leaded = new(3, "L");
                                 }

                                 public sealed partial record CorrectionKind : Code<string>
                                 {
                                     public static readonly CorrectionKind Correction = new("H");
                                 }
                                 """;

    [Fact]
    public void A_code_compiles_with_its_generated_half()
    {
        var run = GeneratorDriverFixture.Run([("Codes.cs", Codes)], new CodeGenerator());

        var errors = Compiled(run).GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error);

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(errors);
        Assert.Equal(2, run.RunResult.GeneratedTrees.Length);
    }

    [Theory]
    [InlineData("public partial record Loose : Code<string> { public static readonly Loose A = new(\"A\"); }", "'sealed partial'")]
    [InlineData("public sealed record Whole : Code<string> { public static readonly Whole A = new(\"A\"); }", "'sealed partial'")]
    [InlineData("public sealed partial record Measured : Code<decimal> { }", "stored as a string, an int")]
    public void A_code_Rask_cannot_complete_is_RASK317(string declaration, string said)
    {
        var run = GeneratorDriverFixture.Run([("Codes.cs", "using Rask.Values;\nnamespace Shop;\n" + declaration)], new CodeGenerator());

        var diagnostic = Assert.Single(run.RunResult.Diagnostics);

        Assert.Equal("RASK317", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(said, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void Two_values_stored_as_the_same_value_are_RASK318()
    {
        const string source = """
                              using Rask.Values;
                              namespace Shop;
                              public sealed partial record Fuel : Code
                              {
                                  public static readonly Fuel Diesel = new(1, "D");
                                  public static readonly Fuel Petrol = new(1, "P");
                              }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());

        var diagnostic = Assert.Single(run.RunResult.Diagnostics);
        Assert.Equal("RASK318", diagnostic.Id);
        Assert.Contains("'Diesel' and 'Petrol' of Fuel are both stored as 1", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ordering_a_query_by_a_codes_name_is_RASK316()
    {
        const string reads = """
                             using System.Linq;
                             namespace Shop;
                             public sealed class Order { public FuelType FuelType { get; set; } = FuelType.Diesel; }
                             public static class Reads
                             {
                                 public static IQueryable<Order> ByName(IQueryable<Order> orders) => orders.OrderBy(o => o.FuelType.Name);
                             }
                             """;

        var found = await Rask316(reads);

        var diagnostic = Assert.Single(found);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("names live in code, not in the database", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("order by 'o.FuelType' itself", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comparing_ordering_and_listing_by_the_code_itself_and_naming_it_in_memory_are_left_alone()
    {
        const string reads = """
                             using System.Collections.Generic;
                             using System.Linq;
                             namespace Shop;
                             public sealed class Order { public FuelType FuelType { get; set; } = FuelType.Diesel; }
                             public static class Reads
                             {
                                 public static IQueryable<Order> Diesels(IQueryable<Order> orders, FuelType[] wanted) =>
                                     orders.Where(o => o.FuelType == FuelType.Diesel || wanted.Contains(o.FuelType)).OrderBy(o => o.FuelType);

                                 public static IEnumerable<string> Names(IEnumerable<Order> orders) => orders.Select(o => o.FuelType.Name);
                             }
                             """;

        var found = await Rask316(reads);

        Assert.Empty(found);
    }

    private static async Task<IReadOnlyList<Diagnostic>> Rask316(string reads)
    {
        var run = GeneratorDriverFixture.Run([("Codes.cs", Codes), ("Reads.cs", reads)], new CodeGenerator());
        var diagnostics = await Compiled(run)
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new CodeInQueryAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. diagnostics.Where(static d => d.Id == "RASK316")];
    }

    private static Compilation Compiled(GeneratorRun run) => run.Compilation.AddSyntaxTrees(run.RunResult.GeneratedTrees);
}
