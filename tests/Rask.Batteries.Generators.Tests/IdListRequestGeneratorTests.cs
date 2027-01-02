using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A list of ids an entry is handed is one member of its request, read off the collection of its name whose rows hold such an
///     id; where they hold two, or the step's list says nothing of which, nothing is guessed.
/// </summary>
public class IdListRequestGeneratorTests
{
    private const string Depot = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;

        namespace Shop;

        public readonly partial record struct StandId(Guid Value);

        public sealed partial class Stand : Aggregate<StandId>
        {
        }

        public sealed partial class Depot : Aggregate<Guid>
        {
            public HasMany<DepotStand> Stands { get; } = [];
            public HasMany<Hose> Hoses { get; } = [];

            public void Draw(IReadOnlyList<StandId> stands) { }
            public void Keep(StandId[] standIds) { }
            public void Try(List<StandId> spares) { }
            public void Couple(IReadOnlyList<StandId> hoses) { }
        }

        public sealed partial class DepotStand : Entity<int>
        {
            public StandId Stand { get; private set; }
            public int Order { get; private set; }
        }

        public sealed partial class Hose : Entity<int>
        {
            public StandId From { get; private set; }
            public StandId To { get; private set; }
        }
        """;

    [Fact]
    public void The_member_holds_the_ids_themselves_and_is_read_off_the_collection_that_keeps_them()
    {
        var forms = Run().GeneratedSource("Shop.Depot.OperationForms");

        Assert.Contains("public global::System.Collections.Generic.List<global::Shop.StandId> Stands { get; set; } = [];", forms, StringComparison.Ordinal);
        Assert.Contains("Stands = [.. global::System.Linq.Enumerable.Select(aggregate.Stands, static __c => __c.Stand)]", forms, StringComparison.Ordinal);
        Assert.Contains("StandIds = [.. global::System.Linq.Enumerable.Select(aggregate.Stands, static __c => __c.Stand)]", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Spares = [.. ", forms, StringComparison.Ordinal);
    }

    // Opened empty and saved, it would clear the collection it could not read.
    [Fact]
    public void A_collection_whose_rows_name_two_such_ids_gives_its_entry_no_request()
    {
        var run = Run();

        Assert.DoesNotContain("CoupleRequest", run.GeneratedSource("Shop.Depot.OperationForms"), StringComparison.Ordinal);
        Assert.Contains(" Couple(", run.GeneratedSource("Shop.Depot.Operations"), StringComparison.Ordinal);
    }

    // The ids nobody declared, of rows in another namespace: names that bind to nothing while the generators run.
    private static string Mast(string members, string used = "") => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;

        namespace Shop.Lamps
        {
            public sealed partial class Lamp : Aggregate<LampId> { }

            public sealed partial class Bulb : Aggregate<BulbId> { }
        }

        namespace Shop.Masts
        {
            using Shop.Lamps;

            public abstract class Lit : Aggregate<MastId>
            {
                public BelongsToMany<Lamp> Spares { get; } = [];
            }

            public sealed partial class Mast : Lit
            {
                public BelongsToMany<Lamp> Lamps { get; } = [];
                public BelongsToOneOrMany<Lamp> Burning { get; } = [];
                public HasOneOrMany<Rung> Rungs { get; } = [];
                public int Bulbs { get; private set; }
                public IReadOnlyList<LampId> SeenIds { get; private set; } = [];
                private BelongsToMany<Lamp> Hidden { get; } = [];

                {{members}}
            }

            public sealed partial class Rung : Entity<int>
            {
                public BelongsTo<Lamp> Lamp { get; private set; }
            }

            public static class Used
            {
                public static async Task It(MastId id)
                {
                    await Task.CompletedTask;
                    {{used}}
                }
            }
        }
        """;

    [Theory]
    [InlineData("IReadOnlyList<LampId> lamps", "Lamps", "aggregate.Lamps, static __r => ", ")__r.Key!)]")]
    [InlineData("LampId[] lampIds", "LampIds", "aggregate.Lamps, static __r => ", ")__r.Key!)]")]
    [InlineData("List<LampId> burning", "Burning", "aggregate.Burning, static __r => ", ")__r.Key!)]")]
    [InlineData("IEnumerable<LampId> spareIds", "SpareIds", "aggregate.Spares, static __r => ", ")__r.Key!)]")]
    [InlineData("IReadOnlyList<LampId> rungs", "Rungs", "aggregate.Rungs, static __c => ", "__c.Lamp.Key")]
    [InlineData("IReadOnlyList<LampId> seen", "Seen", "[.. aggregate.SeenIds]", "")]
    public void A_list_of_ids_is_read_off_the_references_of_its_name_whatever_list_holds_them(string parameter, string member, string from, string read)
    {
        var run = RunWithIds(Mast("public void Take(" + parameter + ") { }", "Mast.TakeRequest taken = await Mast.TakeRequest.Of(id);"));

        var filled = run.GeneratedSource("Shop.Masts.Mast.OperationForms").Split('\n')
            .Where(line => line.Contains("new global::Shop.Masts.Mast.TakeRequest", StringComparison.Ordinal) && line.Contains(member + " = [..", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(filled);
        Assert.All(filled, line => Assert.Contains(from, line, StringComparison.Ordinal));
        Assert.All(filled, line => Assert.Contains(read, line, StringComparison.Ordinal));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    // Opened empty and saved, each would clear what it could not read.
    [Theory]
    [InlineData("IReadOnlyList<BulbId> lamps", "Lamps")]
    [InlineData("IReadOnlyList<BulbId> lampIds", "Lamps")]
    [InlineData("IReadOnlyList<BulbId> bulbs", "Bulbs")]
    [InlineData("IReadOnlyList<LampId> hidden", "Hidden")]
    [InlineData("IReadOnlyList<LampRow> lamps", "Lamps")]
    public async Task A_list_named_as_a_member_it_cannot_be_read_off_gives_no_request_and_RASK383_says_why(string parameter, string member)
    {
        var run = RunWithIds(Mast("public sealed record LampRow(LampId Lamp); public void Take(" + parameter + ") { }", "var taken = await Mast.TakeRequest.Of(id);"));

        var refused = Assert.Single(await Analyze(run), static d => d.Id == "RASK383").GetMessage(CultureInfo.InvariantCulture);

        Assert.DoesNotContain("class TakeRequest", string.Concat(run.RunResult.GeneratedTrees.Select(static t => t.ToString())), StringComparison.Ordinal);
        Assert.Contains("'Mast.TakeRequest' is not generated, as its parameter '", refused, StringComparison.Ordinal);
        Assert.Contains("cannot be read off 'Mast." + member + "': its form would open empty, and a save clear it", refused, StringComparison.Ordinal);
    }

    // Nothing is read off a new one, so nothing is lost.
    [Fact]
    public async Task What_makes_a_new_one_has_a_request_whatever_its_lists_are_named()
    {
        var run = RunWithIds(Mast(
            "public static Task<Mast> Create(IReadOnlyList<BulbId> bulbs) => Create<Mast>(() => new Mast { Bulbs = bulbs.Count });",
            "await Mast.Create(new Mast.CreateRequest { Bulbs = [] });"));

        var diagnostics = await Analyze(run);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK383");
    }

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(
            Depot,
            [new OperationGenerator(), new ModelInputGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static GeneratorRun RunWithIds(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ModelInputGenerator(), new TypedIdGenerator(), new BelongsToGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core",
            "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static async Task<IReadOnlyList<Diagnostic>> Analyze(GeneratorRun run)
    {
        var generated = run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static g => CSharpSyntaxTree.ParseText(g.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: g.HintName));
        return await run.Compilation.AddSyntaxTrees(generated)
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UngeneratedRequestAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }
}
