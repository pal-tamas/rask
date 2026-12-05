using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CodeFixes;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The query quick-fixes: a read in <c>Render</c> becomes a query (RASK260), an aggregate's method the entry
///     (RASK261), and an <c>On</c> that only reloads a query <c>.On&lt;E&gt;()</c> on it (RASK263).
/// </summary>
public class QueryCodeFixTests
{
    // Rask.Core's query surface and a model, written by hand: the rules know them by name.
    private const string Surface = """
        namespace Rask.Core
        {
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading;
            using System.Threading.Tasks;

            public abstract class Component
            {
                protected Query<T> Query<T>(Func<T> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => new();
                protected Query<T> Query<T>(Func<Task<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => new();
                protected Query<T> Query<T>(Func<CancellationToken, Task<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => new();
                protected virtual Component? Render() => this;
            }

            public sealed class Query<T>
            {
                public T? Data => default;
                public Query<T> On<TEvent>() => this;
                public Task Reload() => Task.CompletedTask;
            }
        }

        namespace Fleet
        {
            using System.CodeDom.Compiler;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using Rask.Core;
            using Rask.Cqrs;
            using Rask.Data;

            public sealed partial class Driver : Aggregate<int>, IVersioned
            {
                public string Name { get; private set; } = "";
                public void Rename(string name) => Name = name;
            }

            public static class DriverOperations
            {
                extension(Driver)
                {
                    [GeneratedCode("Rask.Operations", "1")]
                    public static Task Rename(int id, int version, string name, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
            }

            public sealed record PumpBoardChanged(int Pump) : IEvent;

            public sealed class PumpBoard
            {
                public List<string> Statuses() => [];
            }

            COMPONENT
        }
        """;

    // The components the fixes below apply to as they stand.
    private const string Reader = """
        public sealed class Board(PumpBoard board) : Component
        {
            protected override Component? Render() => Show(board.Statuses());

            private static Component? Show(List<string>? statuses) => null;
        }
        """;

    private const string Writer = """
        public sealed class Editor : Component
        {
            public async Task Save(Driver driver)
            {
                driver.Rename("Kiss");
            }
        }
        """;

    private const string Reloader = """
        public sealed class Board(PumpBoard board) : Component
        {
            private Query<List<string>> Statuses => Query(() => board.Statuses());

            private void On(PumpBoardChanged e) => Statuses.Reload();
        }
        """;

    // What a property value of "-" stands for in the guard theories: the analyzer left the property out.
    private const string Missing = "-";

    private static string Source(string component) => Surface.Replace("COMPONENT", component, StringComparison.Ordinal);

    private static Task<string> Fix(CodeFixProvider provider, string id, string component) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new QueryAnalyzer(), provider, id, Source(component), "Rask.Data", "Rask.Cqrs");

    private static Task<string> FixAll(CodeFixProvider provider, string id, string component) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(new QueryAnalyzer(), provider, id, Source(component), "Rask.Data", "Rask.Cqrs");

    private static Task<bool> Offered(CodeFixProvider provider, string id, string component) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(new QueryAnalyzer(), provider, id, Source(component), "Rask.Data", "Rask.Cqrs");

    private static Task<bool> OfferedWith(CodeFixProvider provider, string id, string component, params (string Key, string? Value)[] properties) =>
        CodeFixHarness.IsAnalyzerFixOfferedWithAsync(
            new QueryAnalyzer(), provider, id, Source(component),
            properties.Where(p => !string.Equals(p.Value, Missing, StringComparison.Ordinal)).ToImmutableDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            "Rask.Data", "Rask.Cqrs");

    [Fact]
    public async Task The_RASK260_fix_extracts_the_read_into_a_query()
    {
        var component = """
            public sealed class Board(PumpBoard board) : Component
            {
                protected override Component? Render() => Show(board.Statuses());

                private static Component? Show(List<string>? statuses) => null;
            }
            """;

        var fixed_ = await Fix(new QueryExtractCodeFixProvider(), "RASK260", component);

        Assert.Contains("private Query<List<string>> Statuses => Query(() => board.Statuses());", fixed_, StringComparison.Ordinal);
        Assert.Contains("protected override Component? Render() => Show(Statuses.Data);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK261_fix_writes_through_the_entry()
    {
        var component = """
            public sealed class Editor : Component
            {
                public async Task Save(Driver driver)
                {
                    driver.Rename("Kiss");
                }
            }
            """;

        var fixed_ = await Fix(new EntryCallCodeFixProvider(), "RASK261", component);

        Assert.Contains("await Driver.Rename(driver.Id, driver.Version, \"Kiss\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK263_fix_says_the_event_on_the_query_and_deletes_the_On()
    {
        var component = """
            public sealed class Board(PumpBoard board) : Component
            {
                private Query<List<string>> Statuses => Query(() => board.Statuses());

                private void On(PumpBoardChanged e) => Statuses.Reload();
            }
            """;

        var fixed_ = await Fix(new ReloadOnCodeFixProvider(), "RASK263", component);

        Assert.Contains("private Query<List<string>> Statuses => Query(() => board.Statuses()).On<PumpBoardChanged>();", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("void On(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK260_fix_takes_the_await_off_a_read_in_a_member_Render_calls()
    {
        var component = """
            public sealed class Feed
            {
                public Task<int> CountAsync() => Task.FromResult(0);
            }

            public sealed class Board(Feed feed) : Component
            {
                protected override Component? Render() => Show(Count());

                private async Task<int> Count() => await feed.CountAsync();

                private static Component? Show(Task<int> count) => null;
            }
            """;

        var fixed_ = await Fix(new QueryExtractCodeFixProvider(), "RASK260", component);

        Assert.Contains("Query<int>", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> Query(() => feed.CountAsync());", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("await feed.CountAsync()", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK260_fix_is_not_offered_for_a_read_that_takes_a_local_along()
    {
        var component = """
            public sealed class Feed
            {
                public List<string> Latest(int count) => [];
            }

            public sealed class Board(Feed feed) : Component
            {
                protected override Component? Render()
                {
                    var count = 3;
                    return Show(feed.Latest(count));
                }

                private static Component? Show(List<string>? rows) => null;
            }
            """;

        var offered = await Offered(new QueryExtractCodeFixProvider(), "RASK260", component);

        Assert.False(offered);
    }

    [Theory]
    [InlineData(Missing, "List<string>")]
    [InlineData(null, "List<string>")]
    [InlineData("Statuses", Missing)]
    [InlineData("Statuses", null)]
    public async Task The_RASK260_fix_is_not_offered_without_a_name_and_a_type_for_the_query(string? name, string? type)
    {
        var provider = new QueryExtractCodeFixProvider();

        var offered = await OfferedWith(provider, "RASK260", Reader, ("Name", name), ("Type", type));

        Assert.False(offered);
    }

    [Fact]
    public async Task Fix_all_for_RASK260_extracts_the_read_into_a_query()
    {
        var provider = new QueryExtractCodeFixProvider();

        var fixed_ = await FixAll(provider, "RASK260", Reader);

        Assert.Contains("private Query<List<string>> Statuses => Query(() => board.Statuses());", fixed_, StringComparison.Ordinal);
        Assert.Contains("protected override Component? Render() => Show(Statuses.Data);", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""
        public async Task Save(Driver driver)
        {
            System.Func<Task> save = async () =>
            {
                driver.Rename("Kiss");
                await Task.CompletedTask;
            };
            await save();
        }
        """)]
    [InlineData("""
        public async Task Save(Driver driver)
        {
            async Task Rename()
            {
                driver.Rename("Kiss");
                await Task.CompletedTask;
            }

            await Rename();
        }
        """)]
    public async Task The_RASK261_fix_writes_through_the_entry_in_an_async_lambda_or_local_function(string member)
    {
        var component = "public sealed class Editor : Component\n{\n" + member + "\n}";

        var fixed_ = await Fix(new EntryCallCodeFixProvider(), "RASK261", component);

        Assert.Contains("await Driver.Rename(driver.Id, driver.Version, \"Kiss\");", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""
        public void Save(Driver driver)
        {
            driver.Rename("Kiss");
        }
        """)]
    [InlineData("""
        public async Task Save(Driver driver)
        {
            void Rename()
            {
                driver.Rename("Kiss");
            }

            Rename();
            await Task.CompletedTask;
        }
        """)]
    [InlineData("""
        public void Save(Driver driver)
        {
            System.Action rename = () =>
            {
                driver.Rename("Kiss");
            };
            rename();
        }
        """)]
    [InlineData("""
        public void Save(Driver driver)
        {
            System.Action rename = () => driver.Rename("Kiss");
            rename();
        }
        """)]
    [InlineData("""
        public async Task Save(Driver? driver)
        {
            driver?.Rename("Kiss");
            await Task.CompletedTask;
        }
        """)]
    [InlineData("""
        public Editor(Driver driver)
        {
            driver.Rename("Kiss");
        }
        """)]
    [InlineData("""
        public Driver Current
        {
            set
            {
                value.Rename("Kiss");
            }
        }
        """)]
    public async Task The_RASK261_fix_is_not_offered_where_an_await_cannot_stand_for_the_call(string member)
    {
        var component = "public sealed class Editor : Component\n{\n" + member + "\n}";

        var offered = await Offered(new EntryCallCodeFixProvider(), "RASK261", component);

        Assert.False(offered);
    }

    [Theory]
    [InlineData(Missing)]
    [InlineData(null)]
    public async Task The_RASK261_fix_is_not_offered_without_the_aggregate_the_entry_is_on(string? aggregate)
    {
        var provider = new EntryCallCodeFixProvider();

        var offered = await OfferedWith(provider, "RASK261", Writer, ("Aggregate", aggregate), ("Version", "1"));

        Assert.False(offered);
    }

    [Fact]
    public async Task Fix_all_for_RASK261_writes_every_call_through_its_entry()
    {
        var component = """
            public sealed class Editor : Component
            {
                public async Task Save(Driver first)
                {
                    first.Rename("Kiss");
                }

                public async Task SaveAgain(Driver second)
                {
                    second.Rename("Nagy");
                }
            }
            """;

        var fixed_ = await FixAll(new EntryCallCodeFixProvider(), "RASK261", component);

        Assert.Contains("await Driver.Rename(first.Id, first.Version, \"Kiss\");", fixed_, StringComparison.Ordinal);
        Assert.Contains("await Driver.Rename(second.Id, second.Version, \"Nagy\");", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""
        public sealed partial class Board(PumpBoard board) : Component
        {
            private Query<List<string>> Statuses => Query(() => board.Statuses());
        }

        public sealed partial class Board
        {
            private void On(PumpBoardChanged e) => Statuses.Reload();
        }
        """)]
    [InlineData("""
        public sealed class Board(PumpBoard board) : Component
        {
            private Query<List<string>> Statuses
            {
                get { return Query(() => board.Statuses()); }
            }

            private void On(PumpBoardChanged e) => Statuses.Reload();
        }
        """)]
    public async Task The_RASK263_fix_is_not_offered_unless_the_query_is_an_arrow_property_beside_the_On(string component)
    {
        var provider = new ReloadOnCodeFixProvider();

        var offered = await Offered(provider, "RASK263", component);

        Assert.False(offered);
    }

    [Theory]
    [InlineData(Missing, "PumpBoardChanged")]
    [InlineData(null, "PumpBoardChanged")]
    [InlineData("Statuses", Missing)]
    [InlineData("Statuses", null)]
    public async Task The_RASK263_fix_is_not_offered_without_the_query_and_the_event(string? query, string? e)
    {
        var provider = new ReloadOnCodeFixProvider();

        var offered = await OfferedWith(provider, "RASK263", Reloader, ("Query", query), ("Event", e));

        Assert.False(offered);
    }

    [Fact]
    public async Task Fix_all_for_RASK263_says_the_event_on_the_query()
    {
        var provider = new ReloadOnCodeFixProvider();

        var fixed_ = await FixAll(provider, "RASK263", Reloader);

        Assert.Contains("private Query<List<string>> Statuses => Query(() => board.Statuses()).On<PumpBoardChanged>();", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("void On(", fixed_, StringComparison.Ordinal);
    }
}
