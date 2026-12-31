using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Generators.Tests;

/// <summary>
///     A component is given the entries its own code names, and no others. Each case writes the name in the
///     place a component writes code (a second part of a partial class, a nested type, a lambda, an attribute's
///     <c>nameof</c>) and reads the host's own file, so a name found there is the entry the host was given and a
///     name missing is one it was not.
/// </summary>
public class EntryUseTests
{
    private const string Card = """
        public partial class Card : Component
        {
            public string? Note { get; set; }
        }
        """;

    private const string Sidebar = """
        public partial class Sidebar : Component
        {
            public string? Title2 { get; set; }
        }
        """;

    [Fact]
    public void A_component_is_given_the_entry_its_code_names_and_not_the_others()
    {
        var run = Run("""
            public partial class Page : Component { private void Use() { _ = Card; } }
            """ + Card + Sidebar);

        var page = Host(run, "Demo.Page");

        Assert.Contains("global::Demo.Card Card =>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sidebar", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_component_that_names_no_entry_has_no_file_at_all()
    {
        var run = Run("""
            public partial class Page : Component { }
            """ + Card + Sidebar);

        var files = run.Sources.Where(static s => s.HintName.StartsWith("RaskBuilderConsumerEntries.", StringComparison.Ordinal));

        Assert.Empty(files);
    }

    [Fact]
    public void Every_part_of_a_partial_class_counts_and_they_share_one_file()
    {
        var run = Run("""
            public partial class Page : Component { private void Use() { _ = Card; } }
            public partial class Page { private void Other() { _ = Sidebar; } }
            """ + Card + Sidebar);

        var files = run.Sources.Where(static s => s.HintName.EndsWith(".Demo.Page.g.cs", StringComparison.Ordinal)).ToList();

        var page = Assert.Single(files).SourceText.ToString();
        Assert.Contains("global::Demo.Card Card =>", page, StringComparison.Ordinal);
        Assert.Contains("global::Demo.Sidebar Sidebar =>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_that_has_no_base_list_still_counts()
    {
        var run = Run("""
            public partial class Page : Component { }
            public partial class Page { private void Other() { _ = Sidebar; } }
            """ + Card + Sidebar);

        var page = Host(run, "Demo.Page");

        Assert.Contains("global::Demo.Sidebar Sidebar =>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Card", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_in_a_nested_type_is_the_enclosing_components()
    {
        var run = Run("""
            public partial class Page : Component
            {
                private sealed class Helper { public object Make() => Card; }
            }
            """ + Card);

        Assert.Contains("global::Demo.Card Card =>", Host(run, "Demo.Page"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_nested_component_has_a_file_of_its_own_inside_its_enclosing_types()
    {
        var run = Run("""
            public partial class Outer
            {
                public partial class Inner : Component { private void Use() { _ = Card; } }
            }
            """ + Card);

        var inner = Host(run, "Demo.Outer.Inner");

        Assert.Contains("partial class Outer", inner, StringComparison.Ordinal);
        Assert.Contains("partial class Inner", inner, StringComparison.Ordinal);
        Assert.Contains("global::Demo.Card Card =>", inner, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_in_a_lambda_or_a_local_function_counts()
    {
        var run = Run("""
            public partial class Page : Component
            {
                private void Use()
                {
                    System.Func<object> a = () => Sidebar;
                    object Local() => Card;
                    _ = a;
                    _ = Local();
                }
            }
            """ + Card + Sidebar);

        var page = Host(run, "Demo.Page");

        Assert.Contains("Card =>", page, StringComparison.Ordinal);
        Assert.Contains("Sidebar =>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_base_class_and_its_subclass_each_get_what_their_own_code_names()
    {
        var run = Run("""
            public abstract partial class PanelBase : Component { private void Use() { _ = Sidebar; } }
            public partial class Panel : PanelBase { private void Use2() { _ = Card; } }
            """ + Card + Sidebar);

        var baseFile = Host(run, "Demo.PanelBase");
        var panel = Host(run, "Demo.Panel");

        Assert.Contains("Sidebar =>", baseFile, StringComparison.Ordinal);
        Assert.DoesNotContain("Card =>", baseFile, StringComparison.Ordinal);
        Assert.Contains("Card =>", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Sidebar =>", panel, StringComparison.Ordinal);
        AssertCompiles("""
            public abstract partial class PanelBase : Component { private void Use() { _ = Sidebar; } }
            public partial class Panel : PanelBase { private void Use2() { _ = Card; } }
            """ + Card + Sidebar);
    }

    [Fact]
    public void A_generic_component_is_given_its_entries_inside_its_own_type_parameters()
    {
        const string source = """
            public partial class Panel<T> : Component { private void Use() { _ = Card; } }
            public partial class Panel<TKey, TValue> : Component { private void Use() { _ = Sidebar; } }
            """ + Card + Sidebar;
        var run = Run(source);

        var one = Host(run, "Demo.Panel`1");
        var two = Host(run, "Demo.Panel`2");

        Assert.Contains("partial class Panel<T>", one, StringComparison.Ordinal);
        Assert.Contains("Card =>", one, StringComparison.Ordinal);
        Assert.Contains("partial class Panel<TKey, TValue>", two, StringComparison.Ordinal);
        Assert.Contains("Sidebar =>", two, StringComparison.Ordinal);
        AssertCompiles(source);
    }

    [Fact]
    public void A_name_that_is_both_a_type_and_an_entry_binds_the_way_it_always_did()
    {
        AssertCompiles("""
            public partial class Page : Component
            {
                private readonly Card _kept = new Card();
                private Card Make() => Card;
                private System.Type Of() => typeof(Card);
                private object Use() => new { _kept, Of = Of(), Made = Make() };
            }
            """ + Card);
    }

    [Fact]
    public void A_name_in_nameof_and_in_an_attribute_argument_counts()
    {
        var run = Run("""
            [System.ComponentModel.Description(nameof(Card))]
            public partial class Page : Component { private string Use() => nameof(Sidebar); }
            """ + Card + Sidebar);

        var page = Host(run, "Demo.Page");

        Assert.Contains("Card =>", page, StringComparison.Ordinal);
        Assert.Contains("Sidebar =>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_line_that_does_not_compile_yet_still_counts()
    {
        var run = Run("""
            public partial class Page : Component { private void Use() { var typing = Card.; } }
            """ + Card);

        var page = Host(run, "Demo.Page");

        Assert.Contains("Card =>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_component_never_gets_an_entry_named_like_itself_or_like_its_own_member()
    {
        var run = Run("""
            public partial class Page : Component { private int Sidebar; private void Use() { _ = Page; _ = Sidebar; _ = Card; } }
            """ + Card + Sidebar);

        var page = Host(run, "Demo.Page");

        Assert.Contains("Card =>", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Sidebar =>", page, StringComparison.Ordinal);
        Assert.DoesNotContain(" Page =>", page, StringComparison.Ordinal);
    }

    [Fact]
    public void A_library_components_entry_is_given_to_the_component_that_names_it()
    {
        var library = BuilderGeneratorHarness.Compile("""
            using Rask.Core;
            namespace Lib;
            public partial class LibCard : Component { }
            public partial class LibOther : Component { }
            """, "Lib");
        using var stream = new MemoryStream();
        var emit = library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        stream.Position = 0;

        var run = BuilderGeneratorHarness.Run("""
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { private void Use() { _ = LibCard; } }
            """, [MetadataReference.CreateFromStream(stream)], entries: "Used");

        var page = Host(run, "Demo.Page");

        Assert.Contains("global::RaskEntriesLib.LibCard", page, StringComparison.Ordinal);
        Assert.DoesNotContain("LibOther", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Components_of_one_name_in_two_namespaces_each_have_their_own_file()
    {
        var run = BuilderGeneratorHarness.Run("""
            using Rask.Core;
            namespace One { public partial class Page : Component { private void Use() { _ = Card; } } }
            namespace Two { public partial class Page : Component { private void Use() { _ = Card; } } }
            namespace Demo { public partial class Card : Component { } }
            """, null, entries: "Used");

        var names = run.Sources.Select(static s => s.HintName).Where(static n => n.EndsWith(".Page.g.cs", StringComparison.Ordinal)).ToList();

        Assert.Equal(["RaskBuilderConsumerEntries.One.Page.g.cs", "RaskBuilderConsumerEntries.Two.Page.g.cs"], names.OrderBy(static n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Code_that_another_generator_writes_is_not_seen_so_the_name_has_to_be_written_in_the_components_own_code()
    {
        const string page = """
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { }
            public partial class Card : Component { public string? Note { get; set; } }
            """;

        var compilation = CompileWithOtherGenerator(page);

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void Writing_the_name_in_the_components_own_code_too_gives_it_to_the_part_another_generator_writes()
    {
        const string page = """
            using Rask.Core;
            namespace Demo;
            public partial class Page : Component { private void Own() { _ = Card; } }
            public partial class Card : Component { public string? Note { get; set; } }
            """;

        var compilation = CompileWithOtherGenerator(page);

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);
        Assert.Empty(errors);
    }

    [Fact]
    public void Typing_in_one_component_writes_only_that_components_file_again()
    {
        var session = BuilderGeneratorHarness.BuilderSession.Start(
            "using Rask.Core; namespace Demo; public partial class A : Component { private void Use() { _ = Card; } }",
            "using Rask.Core; namespace Demo; public partial class B : Component { private void Use() { _ = Sidebar; } }",
            "using Rask.Core; namespace Demo; public partial class C : Component { private void Use() { _ = Card; _ = Sidebar; } }",
            "using Rask.Core; namespace Demo; public partial class Card : Component { }",
            "using Rask.Core; namespace Demo; public partial class Sidebar : Component { }");

        var again = session.Edit(0, "using Rask.Core; namespace Demo; public partial class A : Component { private void Use() { _ = Card; _ = Sidebar; } }");

        Assert.Equal(["Demo.A"], again);
    }

    [Fact]
    public void Typing_something_that_names_no_entry_writes_no_file_again()
    {
        var session = BuilderGeneratorHarness.BuilderSession.Start(
            "using Rask.Core; namespace Demo; public partial class A : Component { private void Use() { _ = Card; } }",
            "using Rask.Core; namespace Demo; public partial class Card : Component { }");

        var again = session.Edit(0, "using Rask.Core; namespace Demo; public partial class A : Component { private void Use() { _ = Card; var typed = 1; } }");

        Assert.Empty(again);
    }

    [Fact]
    public void Adding_a_component_writes_the_files_of_the_components_that_name_it_and_no_other()
    {
        var session = BuilderGeneratorHarness.BuilderSession.Start(
            "using Rask.Core; namespace Demo; public partial class A : Component { private void Use() { _ = Extra; } }",
            "using Rask.Core; namespace Demo; public partial class B : Component { private void Use() { _ = Card; } }",
            "using Rask.Core; namespace Demo; public partial class Card : Component { }");

        var again = session.Add("using Rask.Core; namespace Demo; public partial class Extra : Component { }");

        Assert.Equal(["Demo.A"], again);
    }

    private static string Host(BuilderGeneratorHarness.BuilderRun run, string metadataName) =>
        run.Source("RaskBuilderConsumerEntries." + metadataName + ".g.cs");

    private static BuilderGeneratorHarness.BuilderRun Run(string members) =>
        BuilderGeneratorHarness.Run("using Rask.Core;\nnamespace Demo;\n" + members, null, entries: "Used");

    private static void AssertCompiles(string members)
    {
        var compilation = BuilderGeneratorHarness.Compile("using Rask.Core;\nnamespace Demo;\n" + members, entries: "Used");

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error);

        Assert.Empty(errors);
    }

    // The component generator plus a second one that adds a part to Page naming `Card`, the way a generator that
    // writes an example or a wrapper into a component would.
    internal static Compilation CompileWithOtherGenerator(string source, string? entries = "Used")
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver
            .Create([new ComponentFactoryGenerator().AsSourceGenerator(), new PartWriter().AsSourceGenerator()], null,
                new CSharpParseOptions(LanguageVersion.Latest), BuilderGeneratorHarness.SurfaceOptions(entries))
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);

        return generated;
    }

    private sealed class PartWriter : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (spc, _) => spc.AddSource(
                "Page.Example.g.cs",
                "namespace Demo { public partial class Page { private object Written() => Card.Note(\"x\"); } }"));
    }
}
