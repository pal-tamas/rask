using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK043 / RASK118. Markup is written in a component, where the entries are inherited members. Anywhere else
///     the simple name binds to the component TYPE and the compiler says CS0119 / CS0021 / CS0120, which names neither
///     Rask nor the fix. These pin that the analyzer asks for a component, and that it stays quiet wherever the name
///     really does resolve.
/// </summary>
public class FactoryNotImportedAnalyzerTests
{
    // A component library plus one caller. `Generated.Card` is the factory the caller is missing; it is
    // hand-written here rather than generated, since this test drives the ANALYZER, not the emission.
    private const string Library = """
        using Rask.Core;

        namespace Demo.Ui
        {
            public sealed class Card : Component { }

            public static class Generated
            {
                public static Card Card() => new();
            }
        }
        """;

    [Fact]
    public async Task A_component_named_in_a_non_component_reports_RASK043_asking_for_a_component()
    {
        var d = Assert.Single(await Diagnostics("""
            using Demo.Ui;

            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Card();
                }
            }
            """));

        Assert.Equal("RASK043", d.Id);
        Assert.Contains("'Card'", d.GetMessage(), StringComparison.Ordinal);
        Assert.StartsWith(
            "Markup is written in a component, a test or a mail: make 'Demo.Parts' one (class Parts : Component, partial class Parts : ComponentTest, or partial class Parts : Mail)", d.GetMessage(),
            StringComparison.Ordinal);
        Assert.Contains("CS0119", d.GetMessage(), StringComparison.Ordinal);
    }

    // The children indexer is the other half of a factory call, and a no-argument entry reaches the tree
    // through it alone — so it has to report as well.
    [Fact]
    public async Task The_children_indexer_on_a_component_type_reports_RASK043() =>
        Assert.Equal("RASK043", Assert.Single(await Diagnostics("""
            using Demo.Ui;

            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Card["hi"];
                }
            }
            """)).Id);

    // Inside a component the entry is a member of the enclosing type and wins the lookup outright, so
    // this situation cannot arise there.
    [Fact]
    public async Task Inside_a_component_it_stays_quiet() =>
        Assert.Empty(await Diagnostics("""
            using Rask.Core;
            using Demo.Ui;

            namespace Demo
            {
                public sealed class Page : Component
                {
                    public static Card Card => null!;

                    protected override Component? Render() => Card;
                }
            }
            """));

    // A test (: ComponentTest) or a mail (: Mail) reaches RaskMarkup through a base of its own: the entries are its
    // members there too, so a subclass two steps down is as quiet as a component.
    [Fact]
    public async Task Inside_a_class_whose_base_reaches_RaskMarkup_it_stays_quiet() =>
        Assert.Empty(await Diagnostics("""
            using Rask.Core;
            using Demo.Ui;

            namespace Demo
            {
                public abstract partial class TestBase : RaskMarkup { }

                public sealed partial class CardTests : TestBase
                {
                    public static Card Card => null!;

                    public static object Shown() => Card;
                }
            }
            """));

    [Fact]
    public async Task A_type_that_is_not_a_component_is_not_its_business() =>
        Assert.Empty(await Diagnostics("""
            namespace Demo
            {
                public sealed class Ticket { }

                public static class Parts
                {
                    public static object? Build() => null;
                }
            }
            """));

    // A qualified call already says where it comes from.
    [Fact]
    public async Task A_qualified_factory_call_is_not_reported() =>
        Assert.Empty(await Diagnostics("""
            namespace Demo
            {
                public static class Parts
                {
                    public static object Build() => Demo.Tw.Generated.Card();
                }
            }
            """));

    // The real thing, not a stand-in: this is the exact shape the discovery migration produced ~1,700
    // times. Outside a host `Div` used to lose to the type Div (CS0119); the type is HTMLDivElement now, so the
    // name resolves to nothing (CS0103), and RASK043 still says why.
    [Fact]
    public async Task The_real_Rask_Core_tags_are_reported()
    {
        const string body = """
            namespace Demo
            {
                internal static class Parts
                {
                    public static object Loading() => Div(Class: "spinner");
                }
            }
            """;

        var d = Assert.Single(await Diagnostics("using Rask.Core.Components;\n" + body));

        Assert.Equal("RASK043", d.Id);
        Assert.Contains("'Div'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("make 'Demo.Parts' one", d.GetMessage(), StringComparison.Ordinal);
    }

    // #1306: a mail body built in a job. The receipt is a real component with a step, and the builder
    // surface is generated, so the compiler's own CS0120 is the one the developer would have seen alone.
    private const string Receipt = """
        using Rask.Core;

        namespace Shop
        {
            public sealed class OrderReceipt : Component
            {
                public int? OrderId { get; set; }

                public static string Subject => "Your order";

                protected override Component? Render() => null;
            }
        }
        """;

    [Fact]
    public async Task A_chain_step_on_a_component_type_in_a_plain_class_reports_RASK118()
    {
        const string mailer = """
            namespace Shop
            {
                public sealed class ReceiptMailer
                {
                    public object Body() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        var d = Assert.Single(analyzer);
        Assert.Equal("RASK118", d.Id);
        Assert.Contains("'OrderReceipt.OrderId'", d.GetMessage(), StringComparison.Ordinal);
        Assert.StartsWith(
            "Markup is written in a component, a test or a mail: make 'Shop.ReceiptMailer' one (class ReceiptMailer : Component, partial class ReceiptMailer : ComponentTest, or partial class ReceiptMailer : Mail)",
            d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains(compiler, c => c.Id == "CS0120");
    }

    [Fact]
    public async Task Writing_the_chain_in_a_component_silences_RASK118_and_the_chain_compiles()
    {
        const string mail = """
            using Rask.Core;

            namespace Shop
            {
                public sealed partial class ReceiptMail : Component
                {
                    protected override Component? Render() => OrderReceipt.OrderId(42);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mail);

        Assert.Empty(analyzer);
        Assert.Empty(compiler);
    }

    [Fact]
    public async Task A_static_member_or_a_nameof_through_the_component_type_is_not_reported()
    {
        const string mailer = """
            namespace Shop
            {
                public sealed class ReceiptMailer
                {
                    public string Subject() => OrderReceipt.Subject + nameof(OrderReceipt.OrderId);
                }
            }
            """;

        var (analyzer, compiler) = await SurfaceDiagnostics(mailer);

        Assert.Empty(analyzer);
        Assert.Empty(compiler);
    }

    [Fact]
    public async Task An_element_chain_in_a_plain_class_reports_RASK043_on_the_element()
    {
        const string parts = """
            namespace Shop
            {
                public static class Parts
                {
                    public static object Loading() => Div.Class("spinner");
                }
            }
            """;

        var (analyzer, _) = await SurfaceDiagnostics(parts);

        var d = Assert.Single(analyzer);
        Assert.Equal("RASK043", d.Id);
        Assert.Contains("'Div'", d.GetMessage(), StringComparison.Ordinal);
    }

    private static async Task<(ImmutableArray<Diagnostic> Analyzer, ImmutableArray<Diagnostic> Compiler)>
        SurfaceDiagnostics(string source)
    {
        var compilation = GeneratorDriverFixture.WithBuilderSurface(CSharpCompilation.Create(
            "Shop",
            new[]
            {
                CSharpSyntaxTree.ParseText(Receipt, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
            },
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable)));

        var analyzer = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactoryNotImportedAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        var compiler = compilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return (analyzer, compiler);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(Library, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
            },
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactoryNotImportedAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }
}
