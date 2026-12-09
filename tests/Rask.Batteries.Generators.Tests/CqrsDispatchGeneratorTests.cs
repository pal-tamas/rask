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
    public void Emits_registry_and_invoker_for_a_query_handler()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue(int Id) : IQuery<string>;
            public sealed class GetValueHandler : IQueryHandler<GetValue, string>
            {
                public Task<string> Handle(GetValue query) => Task.FromResult("v");
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", source);
        Assert.Contains("(typeof(global::Demo.GetValue), global::Rask.Cqrs.GeneratedDispatch.Query<global::Demo.GetValue, string>)", source);
        Assert.Contains("DynamicDependency", source);
        Assert.Contains("typeof(global::Demo.GetValueHandler)", source);
        Assert.Contains("global::Rask.Cqrs.IQueryHandler<global::Demo.GetValue, string>", source);
    }

    [Fact]
    public void Every_handler_is_registered_as_a_library_method_group_and_no_invoker_body_is_written()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue(int Id) : IQuery<string?>;
            public sealed class GetValueHandler : IQueryHandler<GetValue, string?>
            {
                public Task<string?> Handle(GetValue query) => Task.FromResult<string?>("v");
            }
            public sealed record Rename(string Name) : ICommand<int>;
            public sealed class RenameHandler : ICommandHandler<Rename, int>
            {
                public Task<int> Handle(Rename command) => Task.FromResult(1);
            }
            public sealed record Placed(int Id) : IEvent;
            public sealed class PlacedHandler : IEventHandler<Placed>
            {
                public Task Handle(Placed e) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskCqrsRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Cqrs.GeneratedDispatch.Query<global::Demo.GetValue, string?>", source, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Cqrs.GeneratedDispatch.Command<global::Demo.Rename, int>", source, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Cqrs.GeneratedDispatch.Publish<global::Demo.Placed>", source, StringComparison.Ordinal);
        Assert.DoesNotContain("private static global::System.Threading.Tasks.Task __", source, StringComparison.Ordinal);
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
    public void A_handlers_authorize_is_recorded_for_local_dispatch_and_allow_anonymous_is_not()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed class AuthorizeAttribute : System.Attribute { public string? Roles { get; set; } }
            public sealed class AllowAnonymousAttribute : System.Attribute;
            public sealed record Wipe : ICommand;
            [Authorize(Roles = "admin")]
            public sealed class WipeHandler : ICommandHandler<Wipe>
            {
                public Task Handle(Wipe command) => Task.CompletedTask;
            }
            public sealed record Peek : ICommand;
            [Authorize, AllowAnonymous]
            public sealed class PeekHandler : ICommandHandler<Peek>
            {
                public Task Handle(Peek command) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("(typeof(global::Demo.Wipe), new global::Rask.Cqrs.RequestAuthorization(new string[] { \"admin\" }, new string[] {  })),", source);
        Assert.DoesNotContain("(typeof(global::Demo.Peek), new global::Rask.Cqrs.RequestAuthorization", source);
    }

    [Fact]
    public void Emits_unit_result_for_a_void_command()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record DoIt : ICommand;
            public sealed class DoItHandler : ICommandHandler<DoIt>
            {
                public Task Handle(DoIt command) => Task.CompletedTask;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("(typeof(global::Demo.DoIt), global::Rask.Cqrs.GeneratedDispatch.Command<global::Demo.DoIt>)", source);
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
    public void RASK028_reports_ambiguous_handler()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IQuery<int>;
            public sealed class HandlerOne : IQueryHandler<GetValue, int>
            {
                public Task<int> Handle(GetValue query) => Task.FromResult(1);
            }
            public sealed class HandlerTwo : IQueryHandler<GetValue, int>
            {
                public Task<int> Handle(GetValue query) => Task.FromResult(2);
            }
            """);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK028");
    }

    [Fact]
    public void RASK029_reports_handler_without_public_constructor()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IQuery<int>;
            public sealed class PrivateHandler : IQueryHandler<GetValue, int>
            {
                private PrivateHandler() { }
                public Task<int> Handle(GetValue query) => Task.FromResult(1);
            }
            """);

        Assert.Contains(run.Diagnostics, d => d.Id == "RASK029");
    }

    /// <summary>
    ///     RASK029 is a <em>Warning</em> that says production will throw: the handler is skipped, so
    ///     dispatching its request fails at runtime. A warning you can miss, announcing a crash and not how
    ///     to avoid it, is the worst shape a diagnostic has — so the remedy is part of the contract (#608).
    /// </summary>
    [Theory]
    // reason under test                              // the remedy it must carry
    [InlineData("private PrivateHandler() { }", "public constructor")]
    public void RASK029_says_how_to_fix_it(string body, string remedy)
    {
        var run = CqrsGeneratorFixture.Run(Preamble + $$"""
            public sealed record GetValue : IQuery<int>;
            public sealed class PrivateHandler : IQueryHandler<GetValue, int>
            {
                {{body}}
                public Task<int> Handle(GetValue query) => Task.FromResult(1);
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
            public sealed record GetValue : IQuery<string>;
            public class Outer
            {
                private sealed class Action : IQueryHandler<GetValue, string>
                {
                    public Task<string> Handle(GetValue query) => Task.FromResult("v");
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
            public sealed record GetValue(int Id) : IQuery<string>;
            public sealed record GetValueHandler : IQueryHandler<GetValue, string>
            {
                public Task<string> Handle(GetValue query) => Task.FromResult("v");
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        var source = run.GeneratedSource("__RaskCqrsRegistry");
        Assert.Contains("(typeof(global::Demo.GetValue), global::Rask.Cqrs.GeneratedDispatch.Query<global::Demo.GetValue, string>)", source);
        Assert.Contains("typeof(global::Demo.GetValueHandler)", source);
    }

    [Fact]
    public void Partial_handler_is_not_reported_as_ambiguous()
    {
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record GetValue : IQuery<int>;
            public partial class SplitHandler : IQueryHandler<GetValue, int>
            {
                public Task<int> Handle(GetValue query) => Task.FromResult(1);
            }
            public partial class SplitHandler : System.IDisposable
            {
                public void Dispose() { }
            }
            """);

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK028");
        Assert.Empty(run.GeneratedCompileErrors());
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
            public sealed record GetValue : IQuery<string>;
            public class Outer
            {
                private sealed class Action : IQueryHandler<GetValue, string>
                {
                    public Task<string> Handle(GetValue query) => Task.FromResult("v");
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
            public sealed record GetValue : IQuery<string>;
            file sealed class Action : IQueryHandler<GetValue, string>
            {
                public Task<string> Handle(GetValue query) => Task.FromResult("v");
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(run.Diagnostics, d => d.Id == "RASK029");
    }

    [Fact]
    public void A_handler_for_a_closed_generic_request_is_still_registered()
    {
        // The guard rejects unsubstituted type parameters, not generics as such — a closed construction
        // is perfectly nameable and must keep working.
        var run = CqrsGeneratorFixture.Run(Preamble + """
            public sealed record Rendered<T>(int Number) : IQuery<string>;
            public sealed class PageHandler : IQueryHandler<Rendered<int>, string>
            {
                public Task<string> Handle(Rendered<int> query) => Task.FromResult("v");
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK029");
        Assert.Contains(
            "typeof(global::Demo.Rendered<int>)",
            run.GeneratedSource("__RaskCqrsRegistry"),
            StringComparison.Ordinal);
    }
}
