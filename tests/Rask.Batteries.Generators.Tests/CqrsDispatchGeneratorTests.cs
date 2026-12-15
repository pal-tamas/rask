namespace Rask.Batteries.Generators.Tests;

public sealed class CqrsDispatchGeneratorTests
{
    private const string Preamble = """
        using System.Threading;
        using System.Threading.Tasks;
        using Rask.Cqrs;
        namespace Demo;
        """;

    [Fact]
    public void Emits_registry_and_invoker_for_an_event_handler()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Placed(int Id) : IEvent;
            public sealed class PlacedHandler : IEventHandler<Placed>
            {
                public Task Handle(Placed e) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", source);
        Assert.Contains("(typeof(global::Demo.Placed), global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.Placed>)", source);
        Assert.Contains("DynamicDependency", source);
        Assert.Contains("typeof(global::Demo.PlacedHandler)", source);
        Assert.Contains("global::Rask.Cqrs.IEventHandler<global::Demo.Placed>", source);
    }

    [Fact]
    public void Every_handler_is_registered_as_a_library_method_group_and_no_request_table_is_written()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Placed(int Id) : IEvent;
            public sealed class PlacedHandler : IEventHandler<Placed>
            {
                public Task Handle(Placed e) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskCqrsRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.Placed>", source, StringComparison.Ordinal);
        Assert.DoesNotContain("private static global::System.Threading.Tasks.Task __", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ReplaceRequests", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ReplaceAuthorization", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_durable_handler_is_recorded_beside_its_event_and_kept_out_of_the_in_memory_fan_out()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Placed(int Id) : IEvent;
            public sealed class Receipt : IDurableHandler<Placed>
            {
                public Task Handle(Placed e) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("ReplaceDurableHandlers(typeof(__RaskCqrsRegistry)", source);
        Assert.Contains("(typeof(global::Demo.Placed), typeof(global::Demo.Receipt), global::Rask.Cqrs.GeneratedDispatch.Durable<global::Demo.Placed, global::Demo.Receipt>)", source);
        Assert.DoesNotContain("global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.Placed>", source);
    }

    [Fact]
    public void A_component_that_handles_an_event_is_a_page_listener_and_never_a_service_handler()
    {
        var run = CqrsGeneratorFixture.Run("""
            using System.Threading.Tasks;
            using Rask.Cqrs;
            namespace Rask.Core { public abstract class Component { } }
            namespace Demo
            {
                public sealed record Placed(int Id) : IEvent;
                public sealed class OrdersPage : Rask.Core.Component, IEventHandler<Placed>
                {
                    public Task Handle(Placed e) => Task.CompletedTask;
                }
                public sealed class Receipt : IEventHandler<Placed>
                {
                    public Task Handle(Placed e) => Task.CompletedTask;
                }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("ReplaceListeners(typeof(__RaskCqrsRegistry)", source);
        Assert.Contains("(typeof(global::Demo.OrdersPage), typeof(global::Demo.Placed), static (component, e) =>", source);
        Assert.Contains("typeof(global::Demo.Receipt)", source);
        Assert.DoesNotContain("typeof(global::Rask.Cqrs.IEventHandler<global::Demo.Placed>), typeof(global::Demo.OrdersPage)", source);
        Assert.DoesNotContain("DynamicallyAccessedMemberTypes.PublicConstructors, typeof(global::Demo.OrdersPage)", source);
    }

    [Fact]
    public void An_app_whose_components_handle_nothing_installs_no_listeners()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Placed(int Id) : IEvent;
            public sealed class Receipt : IEventHandler<Placed>
            {
                public Task Handle(Placed e) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskCqrsRegistry");

        Assert.DoesNotContain("ReplaceListeners", source);
    }

    [Fact]
    public void Emits_notification_fanout()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Ping : IEvent;
            public sealed class PingA : IEventHandler<Ping>
            {
                public Task Handle(Ping n) => Task.CompletedTask;
            }
            public sealed class PingB : IEventHandler<Ping>
            {
                public Task Handle(Ping n) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("(typeof(global::Demo.Ping), global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.Ping>)", source);
        Assert.Contains("TryAddEnumerable", source);
    }

    [Fact]
    public void RASK029_reports_handler_without_public_constructor()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IEvent;
            public sealed class PrivateHandler : IEventHandler<GetValue>
            {
                private PrivateHandler() { }
                public Task Handle(GetValue e) => Task.CompletedTask;
            }
            """);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK029");
    }

    /// <summary>
    ///     RASK029 is a <em>Warning</em> that says production will misbehave: the handler is skipped, so
    ///     its event never reaches it. A warning you can miss, announcing a crash and not how
    ///     to avoid it, is the worst shape a diagnostic has — so the remedy is part of the contract (#608).
    /// </summary>
    [Theory]
    // reason under test                              // the remedy it must carry
    [InlineData("private PrivateHandler() { }", "public constructor")]
    public void RASK029_says_how_to_fix_it(string body, string remedy)
    {
        var run = CqrsGeneratorFixture.Run(Preamble + $$"""
            public sealed record GetValue : IEvent;
            public sealed class PrivateHandler : IEventHandler<GetValue>
            {
                {{body}}
                public Task Handle(GetValue e) => Task.CompletedTask;
            }
            """);

        var message = run.Diagnostics.First(d => d.Id == "RASK029").GetMessage();
        Assert.Contains(" — ", message, StringComparison.Ordinal);
        Assert.Contains(remedy, message, StringComparison.Ordinal);
    }

    /// <inheritdoc cref="RASK029_says_how_to_fix_it" />
    [Fact]
    public void RASK029_on_an_inaccessible_handler_says_how_to_fix_it()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IEvent;
            public class Outer
            {
                private sealed class Action : IEventHandler<GetValue>
                {
                    public Task Handle(GetValue e) => Task.CompletedTask;
                }
            }
            """);

        var message = run.Diagnostics.First(d => d.Id == "RASK029").GetMessage();
        Assert.Contains(" — ", message, StringComparison.Ordinal);
        Assert.Contains("public or internal", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Discovers_a_record_handler()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue(int Id) : IEvent;
            public sealed record GetValueHandler : IEventHandler<GetValue>
            {
                public Task Handle(GetValue e) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("(typeof(global::Demo.GetValue), global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.GetValue>)", source);
        Assert.Contains("typeof(global::Demo.GetValueHandler)", source);
    }

    [Fact]
    public void A_partial_handler_is_registered_once()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IEvent;
            public partial class SplitHandler : IEventHandler<GetValue>
            {
                public Task Handle(GetValue e) => Task.CompletedTask;
            }
            public partial class SplitHandler : System.IDisposable
            {
                public void Dispose() { }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Single(run.GeneratedSource("__RaskCqrsRegistry").Split('\n'), static l => l.Contains("RegisterServices(", StringComparison.Ordinal));
    }

    [Fact]
    public void Emits_nothing_when_there_are_no_handlers()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record NotAHandler(int X);
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.RunResult.Results.SelectMany(r => r.GeneratedSources));
    }

    [Fact]
    public void An_inaccessible_handler_is_skipped_with_RASK029()
    {
        // Regression: a private nested handler used to be emitted as typeof(global::Demo.Outer.H), which
        // fails with CS0122 — the assembly stopped building rather than the handler being skipped.
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IEvent;
            public class Outer
            {
                private sealed class Action : IEventHandler<GetValue>
                {
                    public Task Handle(GetValue e) => Task.CompletedTask;
                }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(run.Diagnostics, d => d.Id == "RASK029");
    }

    [Fact]
    public void A_file_local_handler_is_skipped_with_RASK029()
    {
        // Regression: the generated registry is a separate file, so naming a file-local handler in it
        // fails with CS0234.
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IEvent;
            file sealed class Action : IEventHandler<GetValue>
            {
                public Task Handle(GetValue e) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(run.Diagnostics, d => d.Id == "RASK029");
    }

    [Fact]
    public void A_handler_for_a_closed_generic_event_is_still_registered()
    {
        // The guard rejects unsubstituted type parameters, not generics as such — a closed construction
        // is perfectly nameable and must keep working.
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Page<T>(int Number) : IEvent;
            public sealed class PageHandler : IEventHandler<Page<int>>
            {
                public Task Handle(Page<int> e) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK029");
        Assert.Contains(
            "typeof(global::Demo.Page<int>)",
            run.GeneratedSource("__RaskCqrsRegistry"),
            StringComparison.Ordinal);
    }
}
