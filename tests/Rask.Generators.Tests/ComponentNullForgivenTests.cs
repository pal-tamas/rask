using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

// A component's `= null!`: a [RouteParam] one goes (the router fills it, the chain keeps it optional, RASKSUP004 answers
// CS8618); a plain optional prop is told to be nullable, since dropping it would make it a REQUIRED step (RASK001).
public class ComponentNullForgivenTests
{
    private const string Page = """
        using Rask.Core;
        using Rask.Core.Routing;
        namespace Demo;
        [Route("/loaders/{id}")]
        public partial class LoaderPage : Component
        {
            [RouteParam] public string Id { get; set; } = null!;
            public string Heading { get; set; } = null!;
        }
        """;

    private const string Bare = """
        using Rask.Core;
        using Rask.Core.Routing;
        namespace Demo;
        [Route("/loaders/{id}")]
        public partial class LoaderPage : Component
        {
            [RouteParam] public string Id { get; set; }
        }
        """;

    [Fact]
    public async Task A_route_param_is_told_to_drop_its_null_forgiven_and_a_plain_prop_to_be_nullable()
    {
        var compilation = BuilderGeneratorHarness.Compile(Page);

        var found = await compilation.WithAnalyzers([new NullForgivenInitializerAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        var said = found.Where(static d => d.Id == "RASK199").OrderBy(static d => d.Location.SourceSpan.Start)
            .Select(static d => d.GetMessage().Split('\'')[1] + ":" + d.Properties["Fix"]).ToList();
        Assert.Equal(["Id:Remove", "Heading:Nullable"], said);
    }

    [Fact]
    public void A_route_param_without_an_initializer_stays_an_optional_step_reset_to_null_forgiven()
    {
        var run = BuilderGeneratorHarness.Run(Bare);

        var setters = run.Source("RaskBuilderSetters.g.cs");

        Assert.Contains("__c.Id = null!;", setters, StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK001");
    }

    [Fact]
    public async Task A_route_param_without_an_initializer_compiles_without_CS8618()
    {
        var compilation = BuilderGeneratorHarness.Compile(Bare);

        var all = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new FactorySetMemberSuppressor()))
            .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(all, static d => d.Id == "CS8618" && !d.IsSuppressed);
    }

    [Fact]
    public async Task The_RASK199_fix_makes_a_plain_component_prop_an_optional_step()
    {
        var source = """
            using Rask.Core;
            namespace Demo;
            public partial class Card : Component
            {
                public string Heading { get; set; } = null!;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyNamedAnalyzerFixAsync(
            new NullForgivenInitializerAnalyzer(), new NullForgivenInitializerCodeFixProvider(), "RASK199", source, "RASK199_Nullable");

        Assert.Contains("public string? Heading { get; set; }", fixed_, StringComparison.Ordinal);
    }
}
