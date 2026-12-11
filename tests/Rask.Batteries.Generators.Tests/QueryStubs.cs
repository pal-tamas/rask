namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The query surface of <c>Rask.Core</c>, written by hand: the generator and the rules know it by name, so the tests
///     need its shape, not its behaviour — and a model of drivers to read.
/// </summary>
internal static class QueryStubs
{
    public const string Core = """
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
                protected Command Command(Func<Task> run, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => new();
                protected Command<TArg> Command<TArg>(Func<TArg, Task> run, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => new();
                public Task ReloadOn(object e) => Task.CompletedTask;
                protected virtual Component? Render() => this;
            }

            public sealed class Query<T>
            {
                public T? Data => default;
                public Query<T> On<TEvent>() => this;
                public Query<T> On<TEvent>(Func<TEvent, bool> when) => this;
                public Task Reload() => Task.CompletedTask;
            }

            public sealed class Command { }

            public sealed class Command<TArg> { }

            public static class QuerySites
            {
                public static void Add(Type component, string member, int line, Type[]? reads, Func<Component, object?[]>? key) { }
                public static void AddShared(Type component, string member, int line, Type[] reads) { }
            }
        }
        """;

    public const string Drivers = """
        namespace Fleet
        {
            using System;
            using System.CodeDom.Compiler;
            using System.Collections.Generic;
            using System.Linq.Expressions;
            using System.Threading;
            using System.Threading.Tasks;
            using Rask.Cqrs;
            using Rask.Data;

            public sealed partial class Company : Aggregate<int>
            {
                public string Name { get; private set; } = "";
            }

            public sealed partial class Driver : Aggregate<int>
            {
                public string Name { get; private set; } = "";
                public bool Active { get; private set; }
                public void Rename(string name) => Name = name;
                public void Retire() => Active = false;
                public void Touch() => Active = true;
            }

            public sealed record DriverRead(int Id);

            public static class DriverReads
            {
                extension(Driver)
                {
                    public static ModelQuery<Driver> Where(Expression<Func<Driver, bool>> filter) => null!;
                    public static Task<Driver> Find(int id) => Task.FromResult<Driver>(null!);
                }
            }

            public static class DriverOperations
            {
                extension(Driver)
                {
                    [GeneratedCode("Rask.Operations", "1")]
                    public static Task Rename(int id, string name, CancellationToken cancellationToken = default) => Task.CompletedTask;
                    [GeneratedCode("Rask.Operations", "1")]
                    public static Task Retire(int id, long version, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
            }

            public sealed record DriversChanged(int Count) : IEvent;

            public sealed record CompanyRenamed(int Id) : IEvent;

            public interface IChoiceSource { }

            public interface IChoiceList { }

            public sealed class Picks : IChoiceList
            {
                public int Count() => 0;
            }

            public sealed class DriverFilter
            {
                public string? Search { get; set; }
                public bool OnlyActive { get; set; }
            }

            public sealed class PumpBoard
            {
                public List<string> Statuses() => [];
                public Task<int> CountAsync(int depot, CancellationToken ct) => Task.FromResult(depot);
                public Task<string?> FindAsync(int id, CancellationToken ct) => Task.FromResult<string?>(null);
                public Task ShipAsync(int id) => Task.CompletedTask;
                public string? Name(int id) => null;
                public IChoiceSource Choices() => null!;
                public void Ping() { }
            }
        }
        """;
}
