namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Every <c>Query(…)</c> of a component is described to the runtime from a <c>file</c> class beside it: the member and
///     line <c>[CallerMemberName]</c>/<c>[CallerLineNumber]</c> give, the aggregates the lambda reads, and the component
///     state it reads them under; and every <c>.On&lt;E&gt;()</c> on a query is a listener that reads it again.
/// </summary>
public class QuerySiteGeneratorTests
{
    private static GeneratorRun Run(string component) =>
        GeneratorHarness.Run(
            QueryStubs.Core + QueryStubs.Drivers + "\nnamespace Fleet\n{\n    using System.Threading.Tasks;\n    using Rask.Core;\n" + component + "\n}\n",
            [new QuerySiteGenerator()],
            "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    private const string DriversPage = """
        public sealed class DriversPage : Component
        {
            private readonly DriverFilter _filter = new();
            private int _page = 1;

            public int Size { get; set; } = 20;

            private Query<int> Rows => Query(() => Driver.Where(d => d.Active == _filter.OnlyActive).Count()).On<DriversChanged>();

            public void Next() => _page++;

            private int Offset() => _page * Size;

            private int Shown => _page;
        }
        """;

    [Fact]
    public void A_query_is_registered_with_its_member_its_line_and_the_aggregates_it_reads()
    {
        var run = Run(DriversPage);

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("file static class __DriversPageQueries", registration, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", registration, StringComparison.Ordinal);
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Fleet\.DriversPage\), ""Rows"", \d+, \[typeof\(global::Fleet\.Driver\)\], static component => __Key0", registration);
        Assert.DoesNotContain("typeof(global::Fleet.Company)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_query_over_a_generated_read_face_is_registered_though_its_lambda_does_not_bind_without_it()
    {
        // The real framework, and Note.Where written by the read-model generator beside this one: a generator is not
        // handed what the generators write, so `Note.Where(…)` binds to nothing here, as in every real app.
        var run = GeneratorHarness.Run(
            """
            using System;
            using Rask.Core;
            using Rask.Cqrs;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public sealed record NotesChanged : IEvent;

            public sealed class Search : Component
            {
                private string _search = "";

                private Query<System.Collections.Generic.List<NoteRead>> Hits =>
                    Query(() => Note.Where(n => n.Title.Contains(Term))).On<NotesChanged>();

                private string Term => _search.Trim();

                public void Type(string text) => _search = text;

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Search.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Notes\.Search\), ""Hits"", \d+, \[typeof\(global::Notes\.Note\)\], static component => __Key0", registration);
        Assert.Contains("\"get_Term\"", registration, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Notes.NotesChanged), static (component, e) => ((global::Rask.Core.Component)component).ReloadOn(e)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void The_line_is_the_one_CallerLineNumber_gives_the_call()
    {
        var run = Run(DriversPage);

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");
        var source = run.Compilation.SyntaxTrees.First().ToString().Split('\n');
        var line = Array.FindIndex(source, static l => l.Contains("Rows => Query(", StringComparison.Ordinal)) + 1;

        Assert.Contains("\"Rows\", " + line + ",", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mutable_filter_is_keyed_by_what_it_holds_and_private_state_through_an_accessor()
    {
        var run = Run(DriversPage);

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Field_DriversPage__filter(c)?.Search", registration, StringComparison.Ordinal);
        Assert.Contains("__Field_DriversPage__filter(c)?.OnlyActive", registration, StringComparison.Ordinal);
        Assert.Contains("UnsafeAccessorKind.Field, Name = \"_filter\")]", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("_page", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void State_a_method_of_the_component_reads_is_keyed()
    {
        var run = Run(DriversPage.Replace(".Count())", ".Count() + Offset())", StringComparison.Ordinal)
            .Replace("Query(() => Driver", "Query(async () => await Driver", StringComparison.Ordinal));

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Field_DriversPage__page(c)", registration, StringComparison.Ordinal);
        Assert.Contains("c.Size", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_computed_value_is_keyed_by_its_value()
    {
        var run = Run(DriversPage.Replace(".Count())", ".Count() + Shown)", StringComparison.Ordinal)
            .Replace("Query(() => Driver", "Query(async () => await Driver", StringComparison.Ordinal));

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("UnsafeAccessorKind.Method, Name = \"get_Shown\")]", registration, StringComparison.Ordinal);
        Assert.Contains("__Get_DriversPage_Shown(c)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void An_On_on_a_query_is_a_listener_that_reads_the_component_again()
    {
        var run = Run(DriversPage);

        var registration = run.GeneratedSource("Fleet.DriversPage.Queries");

        Assert.Contains("global::Rask.Cqrs.CqrsRegistry.ReplaceListeners(typeof(__DriversPageQueries),", registration, StringComparison.Ordinal);
        Assert.Contains(
            "(typeof(global::Fleet.DriversPage), typeof(global::Fleet.DriversChanged), static (component, e) => ((global::Rask.Core.Component)component).ReloadOn(e)),",
            registration,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_service_handed_to_the_constructor_is_not_keyed_but_a_value_handed_with_it_is()
    {
        var run = Run("""
            public sealed class ParcelsPage(PumpBoard store, int depot) : Component
            {
                private int? _picked;

                private Query<int> Parcels => Query(ct => store.CountAsync(depot, ct));

                private Query<string?> Picked => Query(ct => _picked is { } id ? store.FindAsync(id, ct) : Task.FromResult<string?>(null));

                private Command<int> Ship => Command(async (int id) => { await store.ShipAsync(id); await Parcels.Reload(); });
            }
            """);

        var registration = run.GeneratedSource("Fleet.ParcelsPage.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("UnsafeAccessorKind.Field, Name = \"<depot>P\")]", registration, StringComparison.Ordinal);
        Assert.Contains("__Captured_ParcelsPage_depot(c)", registration, StringComparison.Ordinal);
        Assert.Contains("__Field_ParcelsPage__picked(c)", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("store", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Ship\"", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_query_over_nothing_the_component_holds_has_no_key()
    {
        var run = Run("""
            public sealed class Board(PumpBoard board) : Component
            {
                private Query<System.Collections.Generic.List<string>> Statuses => Query(() => board.Statuses());
            }
            """);

        var registration = run.GeneratedSource("Fleet.Board.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Fleet\.Board\), ""Statuses"", \d+, \[\], null\);", registration);
    }

    [Fact]
    public void A_query_in_a_method_or_constructor_is_known_by_what_CallerMemberName_says()
    {
        var run = Run("""
            public sealed class Picker : Component
            {
                private readonly Query<int> _count;

                public Picker() => _count = Query(() => 1);

                public Query<int> Of(int n) => Query(() => 2);
            }
            """);

        var registration = run.GeneratedSource("Fleet.Picker.Queries");

        Assert.Contains("\".ctor\"", registration, StringComparison.Ordinal);
        Assert.Contains("\"Of\"", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_collection_in_the_key_is_compared_by_its_items()
    {
        var run = Run("""
            public sealed class Chips : Component
            {
                private readonly System.Collections.Generic.HashSet<int> _picked = [];

                private Query<int> Count => Query(() => _picked.Count);
            }
            """);

        var registration = run.GeneratedSource("Fleet.Chips.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Items.Of(__Field_Chips__picked(c))", registration, StringComparison.Ordinal);
        Assert.Contains("file sealed class __Items", registration, StringComparison.Ordinal);
    }
}
