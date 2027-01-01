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

                                 public sealed partial record PackageType : Code
                                 {
                                     [Display(Name = "Doboz")]
                                     public static readonly PackageType Box = new(1, "D");

                                     [Retired]
                                     public static readonly PackageType Crate = new(3, "L");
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
                              public sealed partial record Package : Code
                              {
                                  public static readonly Package Box = new(1, "D");
                                  public static readonly Package Tube = new(1, "P");
                              }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());

        var diagnostic = Assert.Single(run.RunResult.Diagnostics);
        Assert.Equal("RASK318", diagnostic.Id);
        Assert.Contains("'Box' and 'Tube' of Package are both stored as 1", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ordering_a_query_by_a_codes_name_is_RASK316()
    {
        const string reads = """
                             using System.Linq;
                             namespace Shop;
                             public sealed class Order { public PackageType PackageType { get; set; } = PackageType.Box; }
                             public static class Reads
                             {
                                 public static IQueryable<Order> ByName(IQueryable<Order> orders) => orders.OrderBy(o => o.PackageType.Name);
                             }
                             """;

        var found = await Rask316(reads);

        var diagnostic = Assert.Single(found);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("names live in code, not in the database", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("order by 'o.PackageType' itself", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    // Each way of reading it, at any depth of the query, in a lambda the kit is handed (no query) and in one over rows in memory.
    [Theory]
    [InlineData("orders.Where(o => o.PackageType.Code == \"D\")", "o.PackageType.Code")]
    [InlineData("orders.Where(o => orders.Any(other => other.PackageType.Name == \"x\"))", "other.PackageType.Name")]
    [InlineData("orders.Select(o => o.PackageType.ToString())", "o.PackageType.ToString")]
    [InlineData("orders.Select(o => o.PackageType.Loud())", "o.PackageType.Loud")]
    [InlineData("orders.Where(o => o.PackageType.Equals(PackageType.Box))", null)]
    [InlineData("orders.ToList().Select(o => o.PackageType.Name)", null)]
    [InlineData("new Func<Order, string>(o => o.PackageType.Name)", null)]
    [InlineData("Rask.Kit.Column<Order>(o => o.PackageType.Name)", null)]
    public async Task What_a_query_reads_of_a_code_is_RASK316_and_nothing_else_is(string read, string? said)
    {
        var found = await Rask316($$"""
            using System;
            using System.Linq;
            using System.Linq.Expressions;
            namespace Rask { public static class Kit { public static int Column<T>(Expression<Func<T, object>> of) => 0; } }
            namespace Shop
            {
                public sealed class Order { public PackageType PackageType { get; set; } = PackageType.Box; }
                public static class Said { public static string Loud(this PackageType type) => ""; }
                public static class Reads { public static object Of(IQueryable<Order> orders) => {{read}}; }
            }
            """);

        Assert.Equal(said is null ? [] : [said], found.Select(static d => d.GetMessage().Split('\'')[1]));
    }

    [Fact]
    public async Task Comparing_ordering_and_listing_by_the_code_itself_and_naming_it_in_memory_are_left_alone()
    {
        const string reads = """
                             using System.Collections.Generic;
                             using System.Linq;
                             namespace Shop;
                             public sealed class Order { public PackageType PackageType { get; set; } = PackageType.Box; }
                             public static class Reads
                             {
                                 public static IQueryable<Order> Boxes(IQueryable<Order> orders, PackageType[] wanted) =>
                                     orders.Where(o => o.PackageType == PackageType.Box || wanted.Contains(o.PackageType)).OrderBy(o => o.PackageType);

                                 public static IEnumerable<string> Names(IEnumerable<Order> orders) => orders.Select(o => o.PackageType.Name);
                             }
                             """;

        var found = await Rask316(reads);

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("public sealed partial record Gen<T> : Code<string> { }", "a type of its own, not a generic one")]
    [InlineData("public abstract record Kinds : Code<string> { }\npublic sealed partial record Sub : Kinds { }", "derived from Code or Code<TValue> directly")]
    [InlineData("public class Holder { public sealed partial record Inner : Code<string> { } }", "'partial', and so must 'Holder'")]
    public void A_generic_code_one_derived_from_another_and_one_in_a_type_not_partial_are_RASK317(string declaration, string said)
    {
        var run = GeneratorDriverFixture.Run([("Codes.cs", "using Rask.Values;\nnamespace Shop;\n" + declaration)], new CodeGenerator());

        var diagnostic = Assert.Single(run.RunResult.Diagnostics);

        Assert.Equal("RASK317", diagnostic.Id);
        Assert.Contains(said, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(run.RunResult.GeneratedTrees);
    }

    [Fact]
    public void An_abstract_code_and_a_record_of_another_base_are_left_alone()
    {
        const string source = """
                              using Rask.Values;
                              namespace Shop;
                              public abstract record Kinds : Code<string> { }
                              public record Plain : System.IComparable { public int CompareTo(object? other) => 0; }
                              public record Derived : Plain { }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(run.RunResult.GeneratedTrees);
    }

    [Theory]
    [InlineData("long", "1L", "2L")]
    [InlineData("short", "1", "2")]
    [InlineData("byte", "1", "2")]
    [InlineData("int", "1", "2")]
    public void A_code_stored_as_a_whole_number_compiles_with_its_generated_half(string stored, string first, string second)
    {
        var source = "using Rask.Values;\nnamespace Shop;\npublic sealed partial record Grade : Code<" + stored + ">\n{\n"
                     + "    public static readonly Grade Low = new(" + first + ");\n    public static readonly Grade High = new(" + second + ");\n}\n";

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(Errors(run));
        Assert.Contains("CodeSet<Grade, " + stored + ">", Generated(run), StringComparison.Ordinal);
    }

    [Fact]
    public void Values_are_listed_by_their_display_order_then_as_declared_and_a_name_from_resources_is_left_to_the_runtime()
    {
        const string source = """
                              using System.ComponentModel.DataAnnotations;
                              using Rask.Values;
                              namespace Shop;
                              public sealed partial record Kind : Code<string>
                              {
                                  public static readonly Kind First = new("F");

                                  [Display(Name = "Second", Order = 1)]
                                  public static readonly Kind Second = new Kind("S");

                                  [Display(Name = "Label", ResourceType = typeof(string))]
                                  public static readonly Kind? @class = new("C");

                                  public static Kind Mutable = new("M");

                                  public readonly Kind? Own = null;
                              }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());
        var generated = Generated(run);

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(Errors(run));
        Assert.Contains("static () => [Second, First, @class]", generated, StringComparison.Ordinal);
        Assert.Contains("new string?[] { \"Second\", null, null }", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Values_whose_stored_value_is_no_literal_are_not_compared_for_RASK318()
    {
        const string source = """
                              using Rask.Values;
                              namespace Shop;
                              public sealed partial record Kind : Code<string>
                              {
                                  private const string Letter = "Z";

                                  public static readonly Kind Z = new(Letter);

                                  public static readonly Kind AlsoZ = new(Letter);

                                  public static readonly Kind Late;

                                  public static readonly Kind Copied = Z;

                                  static Kind() => Late = new("L");
                              }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(Errors(run));
    }

    [Fact]
    public void A_code_nested_in_partial_types_of_every_kind_and_one_in_no_namespace_compile_with_their_generated_halves()
    {
        const string nested = """
                              using Rask.Values;
                              namespace Shop;
                              public partial class Outer
                              {
                                  public partial struct Middle
                                  {
                                      public partial record Inner
                                      {
                                          public partial record struct Deep
                                          {
                                              public sealed partial record Kind : Code<string> { public static readonly Kind A = new("A"); }
                                          }
                                      }
                                  }
                              }
                              public partial interface IHolder
                              {
                                  public sealed partial record Mode : Code { public static readonly Mode On = new(1, "ON"); }
                              }
                              """;
        const string global = """
                              using Rask.Values;
                              public sealed partial record Loose : Code<string> { public static readonly Loose A = new("A"); }
                              """;

        var run = GeneratorDriverFixture.Run([("Nested.cs", nested), ("Global.cs", global)], new CodeGenerator());
        var generated = string.Join("\n", run.RunResult.GeneratedTrees.Select(static t => t.ToString()));

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(Errors(run));
        Assert.Equal(3, run.RunResult.GeneratedTrees.Length);
        Assert.Contains("partial record struct Deep", generated, StringComparison.Ordinal);
        Assert.Contains("partial struct Middle", generated, StringComparison.Ordinal);
        Assert.Contains("partial interface IHolder", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_code_declared_in_two_parts_is_written_once()
    {
        const string first = """
                             using Rask.Values;
                             namespace Shop;
                             public sealed partial record Kind : Code<string> { public static readonly Kind A = new("A"); }
                             """;
        const string second = """
                              using Rask.Values;
                              namespace Shop;
                              public sealed partial record Kind : Code<string> { public static readonly Kind B = new("B"); }
                              """;

        var run = GeneratorDriverFixture.Run([("First.cs", first), ("Second.cs", second)], new CodeGenerator());

        Assert.Empty(Errors(run));
        var generated = Assert.Single(run.RunResult.GeneratedTrees).ToString();
        Assert.Matches(@"static \(\) => \[(A, B|B, A)\]", generated);
    }

    [Fact]
    public void What_a_code_declares_itself_is_not_written_again()
    {
        const string source = """
                              using System.Text.Json;
                              using System.Text.Json.Serialization;
                              using Rask.Values;
                              namespace Shop;

                              [JsonConverter(typeof(ModeJson))]
                              public sealed partial record Mode : Code
                              {
                                  public static readonly Mode On = new(1, "ON");

                                  private Mode(int id, string code)
                                      : base(id, code)
                                  {
                                  }

                                  public string Code => "mode " + Value;

                                  public override string Name => "Mode " + Value;

                                  public bool Equals(Mode? other) => other is not null && Value == other.Value;

                                  public override int GetHashCode() => Value;
                              }

                              public sealed partial record Kind : Code<string>
                              {
                                  public static readonly Kind A = new("A");

                                  private Kind(string value)
                                      : base(value)
                                  {
                                  }
                              }

                              public sealed class ModeJson : JsonConverter<Mode>
                              {
                                  public override Mode Read(ref Utf8JsonReader reader, System.Type type, JsonSerializerOptions options) => Mode.Create(reader.GetInt32());

                                  public override void Write(Utf8JsonWriter writer, Mode value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
                              }
                              """;

        var run = GeneratorDriverFixture.Run([("Codes.cs", source)], new CodeGenerator());
        var mode = run.RunResult.GeneratedTrees.Single(static t => t.FilePath.Contains("Mode", StringComparison.Ordinal)).ToString();
        var kind = run.RunResult.GeneratedTrees.Single(static t => t.FilePath.Contains("Kind", StringComparison.Ordinal)).ToString();

        Assert.Empty(run.RunResult.Diagnostics);
        Assert.Empty(Errors(run));
        Assert.DoesNotContain("private Mode(", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("public string Code", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("override string Name", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("public bool Equals", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("__Json", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("private Kind(", kind, StringComparison.Ordinal);
        Assert.Contains("__Json", kind, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("orders.Where(o => o.PackageType.Code == \"D\")", "Code")]
    [InlineData("orders.Select(o => o.PackageType.ToString())", "ToString")]
    [InlineData("orders.Where(o => new[] { 1 }.Any(x => o.PackageType.IsRetired))", "IsRetired")]
    public async Task Any_member_of_a_code_read_in_a_query_is_RASK316(string query, string member)
    {
        var reads = Query("public static object Read(IQueryable<Order> orders) => " + query + ";");

        var found = await Rask316(reads);

        var diagnostic = Assert.Single(found);
        Assert.Contains("reads PackageType." + member + " inside a query", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static object Read(IQueryable<Order> orders) => orders.Where(o => o.PackageType.Equals(PackageType.Box));")]
    [InlineData("public static object Read(IQueryable<Order> orders) => orders.Where(o => PackageType.All.Contains(o.PackageType));")]
    [InlineData("public static string Read(Order order) => order.PackageType.Name;")]
    [InlineData("public static object Read() => Rask.Kit.Column<Order>(o => o.PackageType.Name);")]
    [InlineData("public static System.Func<Order, string> Read() => o => o.PackageType.Name;")]
    public async Task Equals_a_static_member_a_read_outside_a_query_and_a_member_handed_to_the_kit_are_left_alone(string member)
    {
        var found = await Rask316(Query(member));

        Assert.Empty(found);
    }

    private static string Query(string member) =>
        "using System.Linq;\nnamespace Shop\n{\n    public sealed class Order { public PackageType PackageType { get; set; } = PackageType.Box; }\n"
        + "    public static class Reads\n    {\n        " + member + "\n    }\n}\n"
        + "namespace Rask\n{\n    public static class Kit\n    {\n"
        + "        public static int Column<T>(System.Linq.Expressions.Expression<System.Func<T, object>> member) => 0;\n    }\n}\n";

    private static IEnumerable<Diagnostic> Errors(GeneratorRun run) =>
        Compiled(run).GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);

    private static string Generated(GeneratorRun run) => Assert.Single(run.RunResult.GeneratedTrees).ToString();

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
