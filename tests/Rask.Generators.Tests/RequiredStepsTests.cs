using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Generators.Tests;

/// <summary>
///     A required property is a step the chain cannot leave out: until it is taken there is no component to draw, to index
///     or to go on from, so the compiler reports what is missing — whichever way the property is required and wherever the
///     component comes from.
/// </summary>
public sealed class RequiredStepsTests
{
    private const string Requires = "public string Title { get; set; }";
    private const string RequiresByModifier = "public required string Title { get; set; }";
    private const string RequiresAValue = "public int Title { get; set; }";
    private const string RequiresACallback = "public required System.Func<int, string> Title { get; set; }";

    [Theory]
    [InlineData(Requires, "\"t\"")]
    [InlineData(RequiresByModifier, "\"t\"")]
    [InlineData(RequiresAValue, "1")]
    [InlineData(RequiresACallback, "n => \"t\"")]
    public void A_chain_that_leaves_out_a_required_property_does_not_compile(string required, string value)
    {
        string[] missing = ["Card", "Card.Note(\"n\")", "Card[Card]"];
        foreach (var (card, library) in ShapesOf(required))
        {
            Assert.All(missing, chain => Assert.NotEmpty(Errors(card, library, chain)));
            Assert.Empty(Errors(card, library, $"Card.Title({value}).Note(\"n\")"));
        }
    }

    // The component itself, one that inherits the property, one built from services, and each of the first two from a library.
    private static IEnumerable<(string Card, string? Library)> ShapesOf(string required)
    {
        var own = $"public sealed partial class Card : Rask.Core.Component {{ {required} public string? Note {{ get; set; }} }}";
        var inheriting = "public sealed partial class Card : CardBase { public string? Note { get; set; } }";
        var above = $"public abstract partial class CardBase : Rask.Core.Component {{ {required} }}";
        yield return (own, null);
        yield return (inheriting + above, null);
        yield return (own.Replace("Card :", "Card(System.IServiceProvider services) :", StringComparison.Ordinal)
            .Replace("get; set; } }", "get; set; } public object Services => services; }", StringComparison.Ordinal), null);
        yield return (string.Empty, own);
        yield return (inheriting, above);
    }

    private static string[] Errors(string card, string? library, string chain)
    {
        MetadataReference[] references = library is null ? [] : [Library(library)];
        var source = $$"""
            #nullable enable
            {{(library is null ? null : "using Lib;")}}
            namespace Demo;
            {{card}}
            public sealed partial class Page : Rask.Core.Component { protected override Rask.Core.Component? Render() => {{chain}}; }
            """;
        return
        [
            .. Compiled("TestAssembly", source, BuilderGeneratorHarness.Run(source, references), references)
                .GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.ToString()),
        ];
    }

    private static MetadataReference Library(string components)
    {
        var source = "#nullable enable\nnamespace Lib;\n" + components;
        using var image = new MemoryStream();
        var emitted = Compiled("Lib", source, BuilderGeneratorHarness.Run(source, null, assemblyName: "Lib"), []).Emit(image);
        Assert.True(emitted.Success, string.Join('\n', emitted.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Compiled(string name, string source, BuilderGeneratorHarness.BuilderRun run, IEnumerable<MetadataReference> references) =>
        CSharpCompilation.Create(
            name,
            run.Sources.Select(static s => s.SourceText.ToString()).Prepend(source)
                .Select(static s => CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.Latest))),
            GeneratorDriverFixture.BuildReferences().AddRange(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
}
