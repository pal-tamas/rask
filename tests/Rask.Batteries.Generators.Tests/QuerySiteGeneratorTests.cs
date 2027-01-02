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
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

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

    // The one aggregate a projection's query reads is what lets the page check a write keyed by its row's Version.
    [Fact]
    public void A_query_projecting_to_a_row_of_the_apps_own_is_registered_as_reading_the_one_aggregate()
    {
        var run = Run("""
            public sealed record DriverRow(int Id, Rask.Values.RowVersion Version, string Name);

            public sealed class DriverRows : Component
            {
                private Query<Rask.Data.Projection<Driver, DriverRow>> Rows => Query(() => Driver.Where(d => d.Active).Select(d => new DriverRow(d.Id, d.Version, d.Name)));
            }
            """);

        var registration = run.GeneratedSource("Fleet.DriverRows.Queries");

        Assert.Matches(@"QuerySites\.Add(Shared)?\(typeof\(global::Fleet\.DriverRows\), ""Rows"", \d+, \[typeof\(global::Fleet\.Driver\)\][,)]", registration);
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
            using Rask;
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
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Search.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Notes\.Search\), ""Hits"", \d+, \[typeof\(global::Notes\.Note\)\], static component => __Key0", registration);
        Assert.Contains("\"get_Term\"", registration, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Notes.NotesChanged), static (component, e) => ((global::Rask.Core.Component)component).ReloadOn(e)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_method_group_is_registered_exactly_as_the_lambda_that_calls_it()
    {
        const string Page = """
            public sealed class DriversList : Component
            {
                private readonly DriverFilter _filter = new();

                public int Size { get; set; } = 20;

                private Query<int> Rows => Query(READ).On<DriversChanged>();

                private Task<int> Load() => Driver.Where(d => d.Active == _filter.OnlyActive).Count();
            }
            """;
        var lambda = Run(Page.Replace("READ", "() => Load()", StringComparison.Ordinal));
        var group = Run(Page.Replace("READ", "Load", StringComparison.Ordinal));

        var registration = group.GeneratedSource("Fleet.DriversList.Queries");

        Assert.Empty(group.GeneratedCompileErrors());
        Assert.Equal(lambda.GeneratedSource("Fleet.DriversList.Queries"), registration);
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Fleet\.DriversList\), ""Rows"", \d+, \[typeof\(global::Fleet\.Driver\)\], static component => __Key0", registration);
        Assert.Contains("__Field_DriversList__filter(c)?.OnlyActive", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_method_group_off_this_off_component_state_or_static_is_read_as_its_lambda()
    {
        const string Page = """
            public sealed class Depots(StandBoard board) : Component
            {
                private readonly Window _window = new();
                private int _depot = 1;

                private Query<int> Here => Query(READ_HERE);

                private Query<int> There => Query(READ_THERE);

                private Query<int> Fixed => Query(READ_FIXED);

                private Task<int> Count(System.Threading.CancellationToken ct) => board.CountAsync(_depot, ct);

                private static Task<int> Total() => Task.FromResult(3);
            }

            public sealed class Window
            {
                public int From { get; set; }

                public Task<int> Count() => Task.FromResult(From);
            }
            """;
        var lambdas = Run(Page.Replace("READ_HERE", "ct => this.Count(ct)", StringComparison.Ordinal)
            .Replace("READ_THERE", "() => _window.Count()", StringComparison.Ordinal)
            .Replace("READ_FIXED", "() => Depots.Total()", StringComparison.Ordinal));
        var groups = Run(Page.Replace("READ_HERE", "this.Count", StringComparison.Ordinal)
            .Replace("READ_THERE", "_window.Count", StringComparison.Ordinal)
            .Replace("READ_FIXED", "Depots.Total", StringComparison.Ordinal));

        var registration = groups.GeneratedSource("Fleet.Depots.Queries");

        Assert.Empty(groups.GeneratedCompileErrors());
        Assert.Equal(lambdas.GeneratedSource("Fleet.Depots.Queries"), registration);
        Assert.Matches(@"""Here"", \d+, \[\], static component => __Key\d", registration);
        Assert.Contains("__Field_Depots__depot(c)", registration, StringComparison.Ordinal);
        Assert.Contains("__Field_Depots__window(c)?.From", registration, StringComparison.Ordinal);
        Assert.Matches(@"""Fixed"", \d+, \[\], null\);", registration);
    }

    [Fact]
    public void A_method_group_over_a_generated_read_face_is_read_though_the_query_does_not_bind_without_it()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask;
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

                private Query<List<NoteRead>> Hits => Query(Find).On<NotesChanged>();

                private string Term => _search.Trim();

                public void Type(string text) => _search = text;

                private async Task<List<NoteRead>> Find() => await Note.Where(n => n.Title.Contains(Term));

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Search.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Notes\.Search\), ""Hits"", \d+, \[typeof\(global::Notes\.Note\)\], static component => __Key0", registration);
        Assert.Contains("\"get_Term\"", registration, StringComparison.Ordinal);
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

    // State of a type the generated code cannot write, a component's own nested one or one the build makes, was left out of the key without a word: the
    // query then went on showing the rows of the values before.
    [Fact]
    public void State_of_a_type_the_generated_code_cannot_name_is_keyed()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public sealed class Board : Component
            {
                private Kind? _kind;
                private readonly List<Kind> _kinds = [];
                private readonly Filter _filter = new();

                public NoteRead? Chosen { get; set; }

                private Query<List<Kind>> Kinds => Query(() => Task.FromResult(new List<Kind>()));

                private Query<int> Rows => Query(async () => (await Note.Where(n => n.Title == _kind!.Letter)).Count + _kinds.Count + _filter.Name!.Length + _filter.Tags.Count
                    + (Kinds.Data?.Count ?? 0) + (Chosen is null ? 0 : 1));

                public void Turn() { _kind = new("A"); _kinds.Add(_kind); _filter.Name = "a"; }

                protected override Component? Render() => null;

                private sealed record Kind(string Letter);

                private sealed class Filter
                {
                    public string? Name { get; set; }

                    public List<string> Tags { get; set; } = [];
                }
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Board.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        foreach (var part in new[]
                 {
                     "__Raw_Board__kind.GetValue(c)", "__Items.Of(__Raw_Board__kinds.GetValue(c) as global::System.Collections.IEnumerable)",
                     "QuerySites.MemberOf(__Raw_Board__filter.GetValue(c), \"Name\")", "__Items.Of(global::Rask.Core.QuerySites.MemberOf(__Raw_Board__filter.GetValue(c), \"Tags\")",
                     "\"Notes.Board+Filter\"", "QuerySites.RowsOf(__Raw_Board_Kinds.GetValue(c))", "c.Chosen",
                 })
        {
            Assert.Contains(part, registration, StringComparison.Ordinal);
        }
    }

    // The build makes `Note.Count(…)`, so what it returns has no type here, and a call handed it does not bind: the component's own method is run on the
    // component all the same, and what it reads is the query's.
    [Theory]
    [InlineData("Rows(total)")]
    [InlineData("this.Rows((total + 1) / 2)")]
    public void State_read_by_a_method_of_the_component_is_keyed_though_the_call_to_it_does_not_bind(string call)
    {
        var run = GeneratorHarness.Run(
            $$"""
            using System;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public sealed class Board : Component
            {
                public string Sort { get; set; } = "";

                private bool _down;

                private Query<int> Listed => Query(() => Read());

                public void Turn() => _down = !_down;

                private async Task<int> Read()
                {
                    var total = await Note.Count(n => n.Title != "");
                    return await {{call}};
                }

                private Task<int> Rows(int skip) => Task.FromResult(skip + Sort.Length + (_down ? 1 : 0));

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Board.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("c.Sort", registration, StringComparison.Ordinal);
        Assert.Contains("_down", registration, StringComparison.Ordinal);
    }

    // Handed on, a method is run by the call: what it reads and what it is keyed by are the query's. Whether the call binds here or not.
    [Theory]
    [InlineData("Page(Task.FromResult(1), WithReaders)")]
    [InlineData("Page(Note.Where(n => n.Title != \"\"), WithReaders)")]
    [InlineData("Page(Note.Where(n => n.Title != \"\"), this.WithReaders)")]
    public void What_a_method_handed_on_as_an_argument_reads_is_followed(string read)
    {
        var run = GeneratorHarness.Run(
            $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public sealed class Reader : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";
            }

            public sealed class Board : Component
            {
                private string _search = "";

                private Query<int> Rows => Query(() => {{read}});

                public void Type(string text) => _search = text;

                private static async Task<int> Page<T>(T rows, Func<Task<int>> with) => await with();

                private async Task<int> WithReaders() => _search.Length + (await Reader.Where(r => r.Name == "")).Count;

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Board.Queries");

        Assert.Contains("typeof(global::Notes.Reader)", registration, StringComparison.Ordinal);
        Assert.Contains("_search", registration, StringComparison.Ordinal);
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

        Assert.Contains("global::Rask.EventRegistry.ReplaceListeners(typeof(__DriversPageQueries),", registration, StringComparison.Ordinal);
        Assert.Contains(
            "(typeof(global::Fleet.DriversPage), typeof(global::Fleet.DriversChanged), static (component, e) => ((global::Rask.Core.Component)component).ReloadOn(e)),",
            registration,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_service_handed_to_the_constructor_is_not_keyed_but_a_value_handed_with_it_is()
    {
        var run = Run("""
            public sealed class ParcelsPage(StandBoard store, int depot) : Component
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
            public sealed class Board(StandBoard board) : Component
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

    [Fact]
    public void A_generic_or_nested_component_and_a_components_own_Query_method_are_not_registered()
    {
        var run = Run("""
            public sealed class Box<T> : Component
            {
                private Query<int> Count => Query(() => 1);
            }

            public sealed class Outer
            {
                public sealed class Inner : Component
                {
                    private Query<int> Count => Query(() => 1);
                }
            }

            public sealed class Own : Component
            {
                public int Count => Query(2);

                private int Query(int n) => n;
            }
            """);

        var errors = run.GeneratedCompileErrors();

        Assert.Empty(errors);
        Assert.False(run.HasGeneratedSource("Fleet.Box"));
        Assert.False(run.HasGeneratedSource("Fleet.Outer"));
        Assert.False(run.HasGeneratedSource("Fleet.Own"));
    }

    [Fact]
    public void A_query_made_in_a_local_function_or_a_lambda_is_known_by_the_member_around_it()
    {
        var run = Run("""
            public sealed class Picker : Component
            {
                private Query<int>? _made;
                private System.Func<Query<int>>? _later;

                public void Make()
                {
                    Query<int> Local() => Query(() => 2);
                    _made = Local();
                    _later = () => Query(() => 3);
                }
            }
            """);

        var registration = run.GeneratedSource("Fleet.Picker.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(registration, @"QuerySites\.Add\(typeof\(global::Fleet\.Picker\), ""Make"", \d+, \[\], null\);"));
    }

    [Fact]
    public void Every_event_a_query_names_is_heard_in_order_and_what_is_no_event_or_no_query_is_not()
    {
        var run = Run("""
            public sealed class Board : Component
            {
                private Query<int> Count => Query(() => 1).On<DriversChanged>().On<CompanyRenamed>().On<DriverFilter>();
            }

            public sealed class Bell
            {
                public Bell On<T>() => this;
            }

            public sealed class Ringer : Component
            {
                private Bell Rung => new Bell().On<DriversChanged>();
            }
            """);

        var registration = run.GeneratedSource("Fleet.Board.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        var renamed = registration.IndexOf("typeof(global::Fleet.CompanyRenamed), static", StringComparison.Ordinal);
        var changed = registration.IndexOf("typeof(global::Fleet.DriversChanged), static", StringComparison.Ordinal);
        Assert.InRange(renamed, 0, changed - 1);
        Assert.DoesNotContain("DriverFilter", registration, StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("Fleet.Ringer"));
    }

    [Fact]
    public void Every_event_named_after_a_query_over_a_generated_read_face_is_heard()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using Rask.Core;
            using Rask;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public sealed record NotesChanged : IEvent;

            public sealed record NotesRenamed : IEvent;

            public sealed class Search : Component
            {
                private Query<System.Collections.Generic.List<NoteRead>> Hits =>
                    Query(() => Note.Where(n => n.Title.Length > 0)).On<NotesChanged>().On<NotesRenamed>();

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Search.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("typeof(global::Notes.NotesChanged), static", registration, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Notes.NotesRenamed), static", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_face_in_the_lambda_reads_its_aggregate()
    {
        var run = Run("""
            public sealed class Card : Component
            {
                private int _id;

                private Query<DriverRead> Shown => Query(() => new DriverRead(_id));

                public void Pick(int id) => _id = id;
            }
            """);

        var registration = run.GeneratedSource("Fleet.Card.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Fleet\.Card\), ""Shown"", \d+, \[typeof\(global::Fleet\.Driver\)\], static component => __Key0", registration);
    }

    [Fact]
    public void Another_querys_rows_and_what_a_computed_value_or_a_local_function_reads_are_keyed_and_constant_state_is_not()
    {
        var run = Run("""
            public sealed class Ledger : Component
            {
                private readonly int _depot = 3;
                private int _page = 1;
                private Pick? _pick;

                private Command Save => Command(() => Task.CompletedTask);

                private Query<int> Total => Query(() => 4);

                private Window Shown => new(_page);

                private Query<int> Rows => Query(() =>
                {
                    int Twice() => Shown.From * 2;
                    return _depot + Twice() + Total.Data + (Save is null ? 0 : 1) + (_pick is null ? 0 : 1);
                });

                private Query<int> Counted => Query(Count);

                public void Next() => (_page, _pick) = (_page + 1, new Pick());

                private int Count() => 5;

                private sealed class Pick
                {
                }
            }

            public sealed class Window(int from)
            {
                public int From { get; } = from;
            }
            """);

        var registration = run.GeneratedSource("Fleet.Ledger.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Get_Ledger_Total(c).Data", registration, StringComparison.Ordinal);
        Assert.Contains("__Field_Ledger__page(c)", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("_depot", registration, StringComparison.Ordinal);
        Assert.Contains("__Raw_Ledger__pick.GetValue(c)", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("get_Save", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("get_Shown", registration, StringComparison.Ordinal);
        Assert.Matches(@"""Counted"", \d+, \[\], null\);", registration);
    }

    [Fact]
    public void A_static_or_const_member_the_lambda_reads_is_no_state_of_the_instance_and_is_not_keyed()
    {
        var run = Run("""
            public sealed class Tariffs : Component
            {
                private const int PerPage = 20;
                private static int s_depot = 3;

                private static int Region { get; set; } = 7;

                private Query<int> Rows => Query(() => PerPage + s_depot + Region);
            }
            """);

        var registration = run.GeneratedSource("Fleet.Tariffs.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("PerPage", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("s_depot", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("Region", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void What_an_object_initializer_in_the_lambda_sets_is_not_the_components_state()
    {
        var run = Run("""
            public sealed class Filtered : Component
            {
                private Query<int> Rows => Query(() => new DriverFilter { Search = "x", OnlyActive = true }.Search!.Length);
            }
            """);

        var registration = run.GeneratedSource("Fleet.Filtered.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"""Rows"", \d+, \[\], null\);", registration);
    }

    [Fact]
    public void A_read_that_depends_on_the_tenant_alone_is_shared_by_the_tenants_sessions()
    {
        var run = Run("""
            public sealed class Yards : Component
            {
                private Query<int> Levels => Query(() => Stocks.Of());
            }

            public static class Stocks
            {
                public static async Task<int> Of() => await Active() + await Driver.Where(d => !d.Active).Count();

                private static Task<int> Active() => Driver.Where(d => d.Active && d.Name.Length > 0).Count();
            }
            """);

        var registration = run.GeneratedSource("Fleet.Yards.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.AddShared\(typeof\(global::Fleet\.Yards\), ""Levels"", \d+, \[typeof\(global::Fleet\.Driver\)\]\);", registration);
    }

    // An app is free to name its namespace after Rask's: only Rask's own assemblies' session namespaces are refused.
    [Theory]
    [InlineData("Rask.Core.Fleet")]
    [InlineData("Rask.Server.Fleet")]
    [InlineData("Rask.Auth.Fleet")]
    public void A_read_through_the_apps_own_members_is_shared_whatever_its_namespace_starts_with(string ns)
    {
        var run = GeneratorHarness.Run(
            QueryStubs.Core + QueryStubs.Drivers + $$"""

            namespace {{ns}}
            {
                using System.Threading.Tasks;
                using Rask.Core;
                using global::Fleet;

                public sealed class Yards : Component
                {
                    private Query<int> Levels => Query(() => Stocks.Of());
                }

                public static class Stocks
                {
                    public static Task<int> Of() => Active();

                    private static Task<int> Active() => Driver.Where(d => d.Active).Count();
                }
            }
            """,
            [new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource(ns + ".Yards.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(
            @"QuerySites\.AddShared\(typeof\(global::" + System.Text.RegularExpressions.Regex.Escape(ns) + @"\.Yards\), ""Levels"", \d+, \[typeof\(global::Fleet\.Driver\)\]\);",
            registration);
    }

    [Fact]
    public void A_read_over_a_generated_read_face_through_a_static_store_is_shared()
    {
        var run = GeneratorHarness.Run(
            """
            using System;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask.Data;

            namespace Notes;

            public sealed class Note : Aggregate<Guid>
            {
                public string Title { get; private set; } = "";
            }

            public static class NoteCounts
            {
                public static async Task<int> Of()
                {
                    var notes = await Note.Where(n => n.Title != "");
                    return Twice(notes.Count);
                }

                private static int Twice(int count) => count * 2;
            }

            public sealed class Board : Component
            {
                private Query<int> Count => Query(() => NoteCounts.Of());

                protected override Component? Render() => null;
            }
            """,
            [new ReadModelGenerator(), new QuerySiteGenerator()],
            "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

        var registration = run.GeneratedSource("Notes.Board.Queries");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Matches(@"QuerySites\.AddShared\(typeof\(global::Notes\.Board\), ""Count"", \d+, \[typeof\(global::Notes\.Note\)\]\);", registration);
    }

    [Fact]
    public void A_query_over_an_entrys_request_which_the_build_generates_is_keyed_by_the_id_it_asks_for()
    {
        var run = GeneratorHarness.Run(
            """
            using System.Threading.Tasks;
            using Rask;
            using Rask.Core;
            using Rask.Data;

            namespace Notes;

            public sealed partial class Note : Aggregate<int>
            {
                public string Title { get; private set; } = "";

                public void Rename(string title) => Title = title;
            }

            public sealed class NoteEdit : Component
            {
                private int _id = 1;

                private Query<Note.RenameRequest> Model => Query(() => Note.RenameRequest.Of(_id));

                public void Next() => _id++;
            }
            """,
            [new QuerySiteGenerator(), new OperationGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        var registration = run.GeneratedSource("Notes.NoteEdit.Queries");

        Assert.Matches(@"QuerySites\.Add\(typeof\(global::Notes\.NoteEdit\), ""Model"", \d+, \[typeof\(global::Notes\.Note\)\], static component => __Key0", registration);
        Assert.Contains("__Field_NoteEdit__id(c)", registration, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("the component's state", "Driver.Where(d => d.Active == _only).Count()")]
    [InlineData("a service the component holds", "Driver.Where(d => d.Name == board.Name(1)).Count()")]
    [InlineData("the signed-in principal", "Driver.Where(d => d.Name == global::Rask.Current.Principal!.Identity!.Name).Count()")]
    [InlineData("a generated current row other than the tenant's", "Driver.Where(d => d.Name == Driver.Current!.Name).Count()")]
    [InlineData("the clock", "Driver.Where(d => d.Active == (System.DateTime.Now.Year > 2000)).Count()")]
    [InlineData("a service asked for", "Driver.Where(d => d.Name == global::Rask.Current.Service<StandBoard>().Name(1)).Count()")]
    [InlineData("a delegate", "Task.WhenAll(Reader(), Driver.Where(d => d.Active).Count()).ContinueWith(t => t.Result[0], TaskScheduler.Default)")]
    [InlineData("an interface", "Task.WhenAll(Store.Count(), Driver.Where(d => d.Active).Count()).ContinueWith(t => t.Result[0], TaskScheduler.Default)")]
    public void A_read_that_may_depend_on_more_than_the_tenant_stays_the_sessions_own(string reads, string read)
    {
        _ = reads;
        var run = Run($$"""
            public sealed class Yards(StandBoard board) : Component
            {
                private static readonly System.Func<Task<int>> Reader = () => Driver.Where(d => d.Active).Count();
                private static readonly ICount Store = null!;
                private bool _only;

                private Query<int> Levels => Query(() => {{read}});

                public void Flip() => _only = !_only;
            }

            public interface ICount
            {
                Task<int> Count();
            }
            """);

        var registration = run.GeneratedSource("Fleet.Yards.Queries");

        Assert.DoesNotContain("AddShared", registration, StringComparison.Ordinal);
        Assert.Contains("QuerySites.Add(typeof(global::Fleet.Yards), \"Levels\"", registration, StringComparison.Ordinal);
    }

    // Straight, in a member the lambda calls, and in a property that is read through: each would ask for itself to answer itself.
    [Theory]
    [InlineData("Query(async () => (Rows.Data ?? 0) + await Driver.Where(d => d.Active).Count())", "")]
    [InlineData("Query(() => Driver.Where(d => d.Active).Count(Half()))", "private System.Threading.CancellationToken Half() { _ = Rows.Data / 2; return default; }")]
    [InlineData("Query(() => Driver.Where(d => d.Id > Half).Count())", "private int Half => Rows.Data / 2;")]
    public void A_query_that_reads_its_own_rows_is_RASK398(string query, string member)
    {
        var run = Run($$"""
            public sealed class Yards : Component
            {
                private Query<int> Rows => {{query}};

                {{member}}
            }
            """);

        var error = Assert.Single(run.Diagnostics, static d => d.Id == "RASK398");
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, error.Severity);
        Assert.StartsWith("'Rows' reads its own rows", error.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_query_that_reads_another_ones_rows_is_not_RASK398()
    {
        var run = Run("""
            public sealed class Yards : Component
            {
                private Query<int> Rows => Query(() => Driver.Where(d => d.Active).Count());
                private Query<int> Others => Query(() => Driver.Where(d => d.Id > Rows.Data).Count());
                private int Shown => Others.Data;
            }
            """);

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK398");
    }
}
