using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK377 — a tag written as a string where Rask takes a <c>Culture</c> — <c>AddRask(culture: "hu")</c> — names the
///     member to write, and its quick-fix (Fix all too) writes it: <c>AddRask(culture: Culture.Hu)</c>.
/// </summary>
public sealed class CultureTagCodeFixTests
{
    private static string Program(string body, string usings = "") => $$"""
        using Microsoft.Extensions.DependencyInjection;
        using Rask.Server;
        {{usings}}
        public static class Program
        {
            public static void Wire(IServiceCollection services)
            {
                {{body}}
            }
        }
        """;

    [Fact]
    public async Task A_tag_given_as_AddRask_s_culture_is_RASK377_naming_the_member()
    {
        var source = Program("services.AddRask(culture: \"hu\", timeZone: \"Europe/Budapest\");");

        var diagnostics = await Diagnostics(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.StartsWith("Write Culture.Hu for \"hu\"", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_writes_the_member_and_the_using_it_needs()
    {
        var source = Program("services.AddRask(culture: \"hu\");");

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(new CultureTagAnalyzer(), new CultureTagCodeFixProvider(), "RASK377", source);

        Assert.Contains("services.AddRask(culture: Culture.Hu);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("using Rask.Values;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_names_Culture_already_gets_no_second_using()
    {
        var source = Program("services.AddRask(culture: \"hu\");", "using Rask.Values;");

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(new CultureTagAnalyzer(), new CultureTagCodeFixProvider(), "RASK377", source);

        Assert.Equal(1, fixedSource.Split("using Rask.Values;").Length - 1);
        Assert.Contains("culture: Culture.Hu", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_writes_every_tag_of_the_options_in_any_letter_case()
    {
        var source = Program("""
            services.AddRask(configureCulture: c =>
            {
                c.SupportedCultures.Add("en-gb");
                c.SupportedCultures.Add("ZH-hant");
                c.DefaultCulture = "pt-BR";
            });
            """);

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(new CultureTagAnalyzer(), new CultureTagCodeFixProvider(), "RASK377", source);

        Assert.Contains("c.SupportedCultures.Add(Culture.EnGB);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("c.SupportedCultures.Add(Culture.ZhHant);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("c.DefaultCulture = Culture.PtBR;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tag_CLDR_has_no_culture_of_and_a_string_parameter_are_left_to_the_compiler()
    {
        var source = Program("""
            services.AddRask(culture: "xx", timeZone: "hu");
            """);

        var diagnostics = await Diagnostics(source);

        Assert.Empty(diagnostics);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = CSharpCompilation.Create(
            "CultureTags",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return await compilation.WithAnalyzers([new CultureTagAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }
}
