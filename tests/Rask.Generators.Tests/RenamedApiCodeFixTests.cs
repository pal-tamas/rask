using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The quick-fix for a name Rask renamed before 1.0: the compiler's own CS0117, CS1061, CS0103, CS0246 and CS0234 at an
///     app's call site, put right with the new name — and only where the new name is Rask's and binds there. Rask.Cqrs'
///     events are Rask's own now, so <c>Dispatcher</c> is <c>Events</c>, <c>IDispatcher</c> <c>IEvents</c>,
///     <c>AddRaskCqrs</c> <c>AddRaskEvents</c>, and <c>using Rask.Cqrs;</c> comes out.
/// </summary>
public class RenamedApiCodeFixTests
{
    // An app's code as it was written against Rask.Cqrs (TA's PumpBoard, Eszaf's loaders), under the global using of
    // Rask every Rask app has.
    private const string Events = """
        global using Rask;
        using System.Threading.Tasks;
        using Microsoft.Extensions.DependencyInjection;
        using Rask.Cqrs;
        namespace Fuel;
        public sealed record LoadMoved(int Id) : IEvent;
        public sealed class PumpBoard(IDispatcher events)
        {
            public static Task Tell(LoadMoved moved) => Dispatcher.IsOn ? Dispatcher.Publish(moved) : Task.CompletedTask;
            public Task Say(LoadMoved moved) => events.Publish(moved);
            public static void Wire(IServiceCollection services) => services.AddRaskCqrs(o => o.StopOnFirstEventException = false);
            public static int Handlers() => CqrsRegistry.Subscribers().Count + (new CqrsOptions() is null ? 1 : 0);
        }
        """;

    [Fact]
    public async Task The_static_dispatcher_takes_the_name_of_the_events()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0103", Events);

        Assert.Contains("Events.IsOn ? Dispatcher.Publish", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_takes_every_old_type_name_to_its_new_one()
    {
        var names = await CodeFixHarness.ApplyCompilerFixAllAsync(new RenamedApiCodeFixProvider(), "CS0103", Events);
        var types = await CodeFixHarness.ApplyCompilerFixAllAsync(new RenamedApiCodeFixProvider(), "CS0246", Events);

        Assert.Contains("Events.IsOn ? Events.Publish(moved)", names, StringComparison.Ordinal);
        Assert.Contains("EventRegistry.Subscribers()", names, StringComparison.Ordinal);
        Assert.Contains("PumpBoard(IEvents events)", types, StringComparison.Ordinal);
        Assert.Contains("new EventOptions()", types, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_old_registration_call_takes_the_name_of_the_events()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS1061", Events);

        Assert.Contains("services.AddRaskEvents(o => o.StopOnFirstEventException = false)", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_using_of_Rask_Cqrs_comes_out_where_Rask_is_imported_everywhere()
    {
        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", Events);

        Assert.DoesNotContain("Rask.Cqrs", fixedSource, StringComparison.Ordinal);
        Assert.Contains("global using Rask;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_using_of_Rask_Cqrs_reads_Rask_where_nothing_imports_it()
    {
        const string source = """
            using Rask.Cqrs;
            namespace Fuel;
            public sealed record LoadMoved(int Id) : IEvent;
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source);

        Assert.StartsWith("using Rask;\n", fixedSource.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Rask.Cqrs.IEvent", "Rask.IEvent")]
    [InlineData("global::Rask.Cqrs.IEvent", "global::Rask.IEvent")]
    [InlineData("Rask.Cqrs.IDispatcher", "Rask.IEvents")]
    [InlineData("Rask.Cqrs.IEventHandler<Moved>", "Rask.IEventHandler<Moved>")]
    public async Task A_type_named_through_Rask_Cqrs_is_named_through_Rask(string written, string now)
    {
        var source = $$"""
            namespace Fuel;
            public sealed record Moved(int Id) : Rask.IEvent;
            public static class Uses
            {
                public static object? Of({{written}}? value) => value;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source);

        Assert.Contains($"Of({now}? value)", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_type_Rask_Cqrs_had_that_Rask_has_not_is_offered_no_fix()
    {
        const string source = """
            namespace Fuel;
            public static class Uses
            {
                public static object? Of(Rask.Cqrs.RaskValidationException? refused) => refused;
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0234", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_durable_event_named_through_Rask_Cqrs_is_the_outboxs()
    {
        const string source = """
            namespace Fuel;
            public static class Charges
            {
                public static System.Guid? Key() => Rask.Cqrs.DurableEvent.Current?.MessageId;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyCompilerFixAsync(new RenamedApiCodeFixProvider(), "CS0234", source, "Rask.Outbox");

        Assert.Contains("Rask.Outbox.DurableEvent.Current?.MessageId", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Dispatcher_of_the_apps_own_that_is_missing_is_offered_nothing_where_Rask_is_not_imported()
    {
        const string source = """
            namespace Fuel;
            public static class Use
            {
                public static bool On() => Dispatcher.IsOn;
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0103", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_missing_member_on_a_type_of_the_apps_own_is_left_alone()
    {
        const string source = """
            namespace Fuel;
            public sealed class Queue { public void Enqueue(int n) { } }
            public static class Use
            {
                public static void Put(Queue queue) => queue.Add(1);
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS1061", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_missing_static_member_is_left_alone()
    {
        const string source = """
            namespace Fuel;
            public static class Readings { public static int Now() => 1; }
            public static class Use
            {
                public static int At() => Readings.Wall();
            }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0117", source);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_missing_namespace_is_left_alone()
    {
        const string source = """
            using Rask.Background;
            namespace Fuel;
            public static class Use { }
            """;

        var offered = await CodeFixHarness.IsCompilerFixOfferedAsync(new RenamedApiCodeFixProvider(), "CS0234", source);

        Assert.False(offered);
    }
}
