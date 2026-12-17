using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK349: Rask.Cqrs is retired — a shape written against what was taken away names what replaces it, where the
///     compiler alone would say only that a name does not exist. A type of the app's own of the same name is not Rask's,
///     and is never reported.
/// </summary>
public class CqrsRetiredAnalyzerTests
{
    private const string Jobs = """
        using System.Threading.Tasks;
        using Rask;
        using Rask.Jobs;
        namespace Shop;

        public sealed record SendReceipt(int Order) : IJob;

        public sealed record AtPump(int Pump) : IJob<bool>;

        """;

    private const string Shop = """
        using System.Threading.Tasks;
        using Rask;
        namespace Shop;

        public sealed record Order(int Id);

        """;

    [Fact]
    public async Task A_job_handled_as_an_ICommandHandler_is_an_error_naming_IJobHandler()
    {
        var source = Jobs + """
            public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK349", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("ICommandHandler<SendReceipt>", diagnostic.Flagged());
        Assert.Contains("write 'IJobHandler<SendReceipt>' instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("JobCommandHandler", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task A_job_that_answers_handled_as_an_ICommandHandler_names_the_IJobHandler_that_answers()
    {
        var source = Jobs + """
            public sealed class AtPumpHandler : Rask.Cqrs.ICommandHandler<AtPump, bool>
            {
                public Task<bool> Handle(AtPump command) => Task.FromResult(true);
            }
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Rask.Cqrs.ICommandHandler<AtPump, bool>", diagnostic.Flagged());
        Assert.Contains("write 'IJobHandler<AtPump, bool>' instead", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed record GetOrder(int Id) : IQuery<Order>;", "IQuery<Order>", "IQuery")]
    [InlineData("public sealed record PlaceOrder(int Id) : ICommand;", "ICommand", "ICommand")]
    [InlineData("public sealed record PlaceOrder(int Id) : Rask.Cqrs.ICommand<int>;", "Rask.Cqrs.ICommand<int>", "ICommand")]
    [InlineData("public sealed class GetOrderHandler : IQueryHandler<int, Order> { }", "IQueryHandler<int, Order>", "IQueryHandler")]
    [InlineData("public sealed class PlaceOrderHandler : ICommandHandler<int> { }", "ICommandHandler<int>", "ICommandHandler")]
    [InlineData("public sealed class PlaceOrderHandler : ICommandHandler<int, int> { }", "ICommandHandler<int, int>", "ICommandHandler")]
    public async Task A_query_a_command_or_a_handler_base_names_the_read_and_the_write_that_replace_it(string declaration, string flagged, string named)
    {
        var source = Shop + declaration;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains($"is written against {named}, which is retired", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("a read is a Query(() => …) at the call site or a read face", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("an outside caller uses a minimal API", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("RequestBase", diagnostic.Properties["Shape"]);
    }

    [Theory]
    [InlineData("await Dispatcher.Query(order);", "Query", "CS0103")]
    [InlineData("await Dispatcher.Send(order);", "Send", "CS0103")]
    [InlineData("await Events.Send(order);", "Send", "CS0117")]
    [InlineData("await dispatcher.Send(order, default);", "Send", "CS1061")]
    [InlineData("await dispatcher.Query(order);", "Query", "CS1061")]
    public async Task A_query_or_a_command_sent_through_the_dispatcher_is_reported_on_the_verb(string call, string verb, string compiler)
    {
        var source = Shop + $$"""
            public sealed class Checkout(IEvents dispatcher)
            {
                public async Task Place(Order order)
                {
                    {{call}}
                }
            }
            """;

        var diagnostics = await Run(source, compiler);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(verb, diagnostic.Flagged());
        Assert.Contains($"{verb} on the dispatcher is retired", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("DispatchCall", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task A_dispatcher_that_binds_to_nothing_is_still_named_by_its_shape()
    {
        var source = """
            using System.Threading.Tasks;
            namespace Shop;
            public static class Checkout
            {
                public static Task Place(object order) => Dispatcher.Send(order);
            }
            """;

        var diagnostics = await Run(source, "CS0103");

        Assert.Equal("Send", Assert.Single(diagnostics).Flagged());
    }

    [Fact]
    public async Task A_query_or_a_send_of_the_apps_own_and_a_publish_are_not_reported()
    {
        var source = Shop + """
            public sealed class Bus
            {
                public Task<int> Query(Order order) => Task.FromResult(order.Id);
                public Task Send(Order order) => Task.CompletedTask;
            }
            public sealed record Placed(int Id) : IEvent;
            public sealed class Checkout(Bus bus)
            {
                public async Task Place(Order order)
                {
                    await bus.Query(order);
                    await bus.Send(order);
                    await Events.Publish(new Placed(order.Id));
                }
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_pipeline_behavior_is_retired_with_no_replacement()
    {
        var source = Shop + """
            public sealed class Logging<TRequest, TResult> : IPipelineBehavior<TRequest, TResult> { }
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("IPipelineBehavior<TRequest, TResult>", diagnostic.Flagged());
        Assert.Contains("'Logging' is an IPipelineBehavior, which is retired", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("has no replacement", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("PipelineBehavior", diagnostic.Properties["Shape"]);
    }

    [Theory]
    [InlineData("o.AddOpenBehavior(typeof(object))", "AddOpenBehavior")]
    [InlineData("o.AddBehavior<int, int, object>()", "AddBehavior")]
    public async Task Registering_a_pipeline_behavior_says_to_delete_the_call(string call, string verb)
    {
        var source = Shop + $$"""
            public static class Startup
            {
                public static void Wire(Microsoft.Extensions.DependencyInjection.IServiceCollection services) =>
                    services.AddRaskEvents(o => {{call}});
            }
            """;

        var diagnostics = await Run(source, "CS1061");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(verb, diagnostic.Flagged());
        Assert.Contains("delete the call", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("AddBehaviorCall", diagnostic.Properties["Shape"]);
    }

    [Theory]
    [InlineData("IRequestValidator<Order>")]
    [InlineData("IRemoteRequestValidator")]
    public async Task A_request_validator_says_where_the_rule_goes(string written)
    {
        var source = Shop + $"public sealed class OrderRules : {written} {{ }}";

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(written, diagnostic.Flagged());
        Assert.Contains("put the rule on the value object, the aggregate's Rules() or a unique index", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("RequestValidator", diagnostic.Properties["Shape"]);
    }

    [Theory]
    [InlineData("[assembly: RaskCqrsTransport]")]
    [InlineData("[assembly: RaskCqrsTransportAttribute]")]
    public async Task A_transport_names_the_minimal_api_that_replaces_it(string attribute)
    {
        var source = attribute + "\nnamespace Shop;\npublic sealed class Marker;";

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Contains("[RaskCqrsTransport] is retired", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("minimal API", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("CqrsTransport", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task LocalOnly_says_to_delete_the_attribute()
    {
        var source = Shop + """
            [LocalOnly]
            public sealed record Placed(int Id) : IEvent;
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("LocalOnly", diagnostic.Flagged());
        Assert.Contains("delete the attribute", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("LocalOnly", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task OffThread_on_a_type_names_the_static_method_to_write()
    {
        var source = """
            using Rask;
            namespace Shop;
            [OffThread]
            public sealed record ReadWorkbook(byte[] Bytes);
            """;

        var diagnostics = await Run(source, "CS0592");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("OffThread", diagnostic.Flagged());
        Assert.Contains("[OffThread] on the type 'ReadWorkbook' is retired — put it on a static method", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("OffThreadType", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task OffThread_on_a_static_method_is_not_reported()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask;
            namespace Shop;
            public static class Workbooks
            {
                [OffThread]
                public static Task<int> Read(byte[] bytes) => Task.FromResult(bytes.Length);
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Types_and_attributes_of_the_apps_own_with_the_retired_names_are_not_reported()
    {
        var source = """
            using System;
            using System.Threading.Tasks;
            namespace Shop;
            public interface IQuery<T>;
            public interface ICommand;
            public interface ICommand<T>;
            public interface IQueryHandler<TQuery, TResult>;
            public interface ICommandHandler<T> { Task Handle(T value); }
            public interface IPipelineBehavior<TRequest, TResult>;
            public interface IRequestValidator<T>;
            public interface IRemoteRequestValidator;
            public sealed class LocalOnlyAttribute : Attribute;
            public sealed class OffThreadAttribute : Attribute;
            public sealed record GetOrder(int Id) : IQuery<int>, ICommand, ICommand<int>;
            public sealed class Handlers : IQueryHandler<GetOrder, int>, IPipelineBehavior<GetOrder, int>, IRequestValidator<GetOrder>, IRemoteRequestValidator, ICommandHandler<GetOrder>
            {
                public Task Handle(GetOrder value) => Task.CompletedTask;
            }
            [LocalOnly, OffThread]
            public sealed record Placed(int Id);
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_ICommandHandler_of_the_apps_own_over_a_job_is_not_Rask_s_and_is_not_reported()
    {
        var source = Jobs + """
            public interface ICommandHandler<T> { Task Handle(T value); }
            public sealed class SendReceiptLogger : Shop.ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt value) => Task.CompletedTask;
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_job_handler_is_not_reported()
    {
        var source = Jobs + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            public sealed class AtPumpHandler : IJobHandler<AtPump, bool>
            {
                public Task<bool> Handle(AtPump job) => Task.FromResult(true);
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("await Dispatcher.Publish(new Placed(1));", "Dispatcher", "'Dispatcher' is 'Events' now", "CS0103")]
    [InlineData("_ = Dispatcher.IsOn;", "Dispatcher", "write Events.Publish(e)", "CS0103")]
    [InlineData("IDispatcher events = null!; await events.Publish(new Placed(1));", "IDispatcher", "'IDispatcher' is 'IEvents' now", "CS0246")]
    [InlineData("_ = CqrsRegistry.Subscribers();", "CqrsRegistry", "'CqrsRegistry' is 'EventRegistry' now", "CS0103")]
    [InlineData("var options = new CqrsOptions();", "CqrsOptions", "'CqrsOptions' is 'EventOptions' now", "CS0246")]
    [InlineData("new Microsoft.Extensions.DependencyInjection.ServiceCollection().AddRaskCqrs();", "AddRaskCqrs", "write services.AddRaskEvents()", "CS1061")]
    public async Task A_name_the_events_took_into_Rask_under_a_new_one_names_the_new_one(string statement, string flagged, string says, string compiler)
    {
        var source = Shop + $$"""
            public sealed record Placed(int Id) : IEvent;
            public static class Checkout
            {
                public static async Task Place()
                {
                    {{statement}}
                }
            }
            """;

        var diagnostics = await Run(source, compiler, "CS0815");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains(says, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("RenamedEventName", diagnostic.Properties["Shape"]);
    }

    [Fact]
    public async Task A_name_of_the_apps_own_that_was_renamed_in_Rask_is_not_reported()
    {
        var source = Shop + """
            public sealed class Dispatcher { public static bool IsOn => true; }
            public interface IDispatcher;
            public static class Checkout
            {
                public static bool On(IDispatcher? d) => Dispatcher.IsOn && d is null;
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_using_of_Rask_Cqrs_says_to_delete_it()
    {
        var source = """
            using Rask;
            using Rask.Cqrs;
            namespace Shop;
            public sealed record Placed(int Id) : IEvent;
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Cqrs", diagnostic.Flagged());
        Assert.Contains("delete the using", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("CqrsNamespace", diagnostic.Properties["Shape"]);
    }

    [Theory]
    [InlineData("Rask.Cqrs.IEvent", "write Rask.IEvent, not Rask.Cqrs.IEvent")]
    [InlineData("Rask.Cqrs.IDispatcher", "write Rask.IEvents, not Rask.Cqrs.IDispatcher")]
    public async Task A_type_named_through_Rask_Cqrs_names_where_it_is_now(string written, string says)
    {
        var source = $$"""
            namespace Shop;
            public static class Uses
            {
                public static object? Of({{written}}? value) => value;
            }
            """;

        var diagnostics = await Run(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Cqrs", diagnostic.Flagged());
        Assert.Contains(says, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_retired_type_named_through_Rask_Cqrs_is_left_to_its_own_shape()
    {
        var source = """
            namespace Shop;
            public static class Uses
            {
                public static object? Of(Rask.Cqrs.RaskValidationException? value) => value;
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task Every_name_a_test_wrote_in_the_current_shape_is_not_reported()
    {
        var source = Shop + """
            public sealed record Placed(int Id) : IEvent;
            public static class Checkout
            {
                public static async Task Place(IEvents events, Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                {
                    services.AddRaskEvents(o => o.StopOnFirstEventException = false);
                    _ = EventRegistry.Subscribers();
                    await events.Publish(new Placed(1));
                    await Events.Publish(new Placed(2));
                }
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }


    [Fact]
    public void Every_retired_shape_has_a_distinct_name_the_quick_fix_can_pick_it_by()
    {
        var names = CqrsRetiredAnalyzer.Shapes.Select(static s => s.Name).ToList();

        var distinct = names.Distinct(StringComparer.Ordinal).Count();

        Assert.Equal(names.Count, distinct);
        Assert.Equal(
            ["JobCommandHandler", "RequestBase", "DispatchCall", "PipelineBehavior", "AddBehaviorCall", "RequestValidator", "CqrsTransport", "LocalOnly", "OffThreadType", "RenamedEventName", "CqrsNamespace", "CqrsBattery"],
            names);
    }

    // The retired names bind to nothing (CS0246), and a member the dispatcher lost is a missing member (unbound).
    private static Task<IReadOnlyList<Diagnostic>> Run(string source, params string[] unbound) =>
        ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source, unbound: ["CS0246", "CS0234", .. unbound]);
}
