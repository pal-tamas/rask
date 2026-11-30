using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK118 / RASK043 quick-fix: the project's generated Markup class put in reach — imported below the
///     namespace line where that reaches the name, the chain started from <c>Markup.X</c> where it cannot — and the
///     chain that did not compile then does. The harness's project is named <c>Test</c>, so its Markup is
///     <c>Test.Markup</c>.
/// </summary>
public class MarkupImportCodeFixTests
{
    private const string Receipt = """
        using Rask.Core;

        namespace Test.Orders
        {
            public sealed class OrderReceipt : Component
            {
                public int? OrderId { get; set; }

                protected override Component? Render() => null;
            }
        }

        """;

    [Fact]
    public async Task The_RASK118_fix_imports_the_markup_class_below_the_namespace_line_and_the_chain_compiles()
    {
        const string mailer = "using Test.Orders;\n" + Receipt + """
            namespace Test.Mail
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new FactoryNotImportedAnalyzer(), new MarkupImportCodeFixProvider(), "RASK118", mailer);

        Assert.Contains("namespace Test.Mail\n{\n    using static Test.Markup;\n", fixhed.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    // A `using` of the component's namespace beside the import would make the name ambiguous (CS0229), so the chain is
    // started from Markup instead.
    [Fact]
    public async Task The_RASK118_fix_qualifies_where_a_using_beside_the_import_would_make_the_name_ambiguous()
    {
        const string mailer = Receipt + """
            namespace Test.Mail
            {
                using Test.Orders;

                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new FactoryNotImportedAnalyzer(), new MarkupImportCodeFixProvider(), "RASK118", mailer);

        Assert.Contains("public object Body() => Markup.OrderReceipt.OrderId(42);", fixhed, StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    [Fact]
    public async Task The_RASK118_fix_starts_the_chain_from_markup_where_the_component_shares_the_namespace()
    {
        const string mailer = Receipt + """
            namespace Test.Orders
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new FactoryNotImportedAnalyzer(), new MarkupImportCodeFixProvider(), "RASK118", mailer);

        Assert.Contains("public object Body() => Markup.OrderReceipt.OrderId(42);", fixhed, StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    [Fact]
    public async Task The_RASK043_fix_writes_the_import_below_a_file_scoped_namespace()
    {
        const string parts = """
            namespace Test.Parts;

            internal static class Parts
            {
                public static object Loading() => Div.Class("spinner");
            }
            """;

        var fixhed = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new FactoryNotImportedAnalyzer(), new MarkupImportCodeFixProvider(), "RASK043", parts);

        Assert.StartsWith("namespace Test.Parts;\n\nusing static Test.Markup;\n\ninternal static class Parts",
            fixhed.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    // The fixed file, with the builder surface generated over it as a build would: the errors left. Named `Test`, as the
    // fix's own project is, so the generated Markup class is the one the fix wrote the import of.
    private static List<Diagnostic> Errors(string source) =>
        GeneratorDriverFixture.WithBuilderSurface(CSharpCompilation.Create(
                "Test",
                [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
                GeneratorDriverFixture.BuildReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    nullableContextOptions: NullableContextOptions.Enable)))
            .GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
}
