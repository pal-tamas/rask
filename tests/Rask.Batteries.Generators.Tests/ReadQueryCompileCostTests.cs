using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// What a nested query costs to compile beside many models: the rule https://rask.sh/docs/guides/data/ gives an app.
/// </summary>
/// <remarks>
/// A static call on a model type (<c>Silo.Query(…)</c>, <c>Silo.OrderBy(…)</c>) has the compiler infer the generic member of
/// every model's read-access block in scope before it filters them by receiver, and a lambda nested in such a call
/// multiplies that by the models again (https://github.com/dotnet/roslyn/issues/86684): two hundred models in one
/// namespace made one such query take a minute. The blocks are emitted into their model's own namespace, so the
/// models a query pays for are the ones in its caller's namespace. This holds that: a generator change that put the
/// blocks anywhere a namespace of its own cannot escape — the global namespace, one shared namespace — fails here.
/// </remarks>
public class ReadQueryCompileCostTests
{
    private const int CrowdedModels = 150;

    private const string Apart = """
        namespace Apart
        {
            public sealed class Silo : Rask.Data.Aggregate<System.Guid>
            {
                private Silo() { }
                public string Region { get; private set; } = "";
            }

            public sealed class Bin : Rask.Data.Aggregate<System.Guid>
            {
                private Bin() { }
                public System.Guid SiloId { get; private set; }
                public string Name { get; private set; } = "";
            }

            public static class Queries
            {
                public static System.Threading.Tasks.Task<System.Collections.Generic.List<string>> Regions() =>
                    Silo.Query((q, ct) => System.Threading.Tasks.Task.FromResult(q
                        .Where(s => s.Region != "")
                        .GroupBy(s => s.Region)
                        .Select(g => g.Key + ":" + g.Count())
                        .ToList()));

                public static object ByBin() =>
                    Silo.OrderBy(s => Bin.AsQueryable().Where(b => b.SiloId == s.Id).Select(b => b.Name).FirstOrDefault())
                        .Select(s => s.Region);
            }
        }
        """;

    [Fact]
    public void A_nested_query_in_a_namespace_of_its_own_compiles_at_once_beside_a_crowded_one()
    {
        var run = GeneratorHarness.Run("using System.Linq;\n" + Crowded() + Apart, new ReadModelGenerator(), "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");
        var compilation = run.Compilation.AddSyntaxTrees(run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static s => CSharpSyntaxTree.ParseText(s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName,
                cancellationToken: TestContext.Current.CancellationToken)));
        var source = compilation.SyntaxTrees.First(static t => t.FilePath == "Source.cs");
        var queries = source.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>().Single(static c => c.Identifier.ValueText == "Queries");
        _ = compilation.GetDeclarationDiagnostics(TestContext.Current.CancellationToken);

        var clock = Stopwatch.StartNew();
        var errors = compilation.GetSemanticModel(source)
            .GetDiagnostics(queries.Span, TestContext.Current.CancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        clock.Stop();

        Assert.Empty(errors);
        // Well under a second here; a query among the crowded namespace's models takes minutes.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"binding the nested queries took {clock.Elapsed.TotalSeconds:F1}s");
    }

    // Many models, each with the read-access block the generator gives it, in a namespace the query never enters.
    private static string Crowded()
    {
        var source = new StringBuilder("namespace Crowded\n{\n");
        for (var i = 0; i < CrowdedModels; i++)
        {
            source.Append("    public sealed class Model").Append(i).Append(" : Rask.Data.Aggregate<System.Guid> { private Model")
                .Append(i).AppendLine("() { } public string Region { get; private set; } = \"\"; }");
        }

        return source.Append("}\n").ToString();
    }
}
