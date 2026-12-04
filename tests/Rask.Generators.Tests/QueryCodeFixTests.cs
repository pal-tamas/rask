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

    private static string Source(string component) => Surface.Replace("COMPONENT", component, StringComparison.Ordinal);

    private static Task<string> Fix(CodeFixProvider provider, string id, string component) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new QueryAnalyzer(), provider, id, Source(component), "Rask.Data", "Rask.Cqrs");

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
}
