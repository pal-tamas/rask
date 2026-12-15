using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK349: Rask.Cqrs is retired — today, a job handled as an <c>ICommandHandler</c>, which no longer runs it.</summary>
public class CqrsRetiredAnalyzerTests
{
    private const string Jobs = """
        using System.Threading.Tasks;
        using Rask.Cqrs;
        using Rask.Jobs;
        namespace Shop;

        public sealed record SendReceipt(int Order) : IJob;

        public sealed record AtPump(int Pump) : IJob<bool>;

        public sealed record PlaceOrder(int Order) : ICommand;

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

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source, unbound: ["CS0311"]);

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

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source, unbound: ["CS0311"]);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Rask.Cqrs.ICommandHandler<AtPump, bool>", diagnostic.Flagged());
        Assert.Contains("write 'IJobHandler<AtPump, bool>' instead", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ICommandHandler_that_binds_to_nothing_is_still_named_by_its_shape()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask.Jobs;
            namespace Shop;
            public sealed record SendReceipt(int Order) : IJob;
            public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source, unbound: ["CS0246"]);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK349", diagnostic.Id);
        Assert.Contains("'SendReceiptHandler' handles the job 'SendReceipt'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_job_handler_and_a_command_handler_are_not_reported()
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
            public sealed class PlaceOrderHandler : ICommandHandler<PlaceOrder>
            {
                public Task Handle(PlaceOrder command) => Task.CompletedTask;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source);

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

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new CqrsRetiredAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Every_retired_shape_has_a_distinct_name_the_quick_fix_can_pick_it_by()
    {
        var names = CqrsRetiredAnalyzer.Shapes.Select(static s => s.Name).ToList();

        var distinct = names.Distinct(StringComparer.Ordinal).Count();

        Assert.Equal(names.Count, distinct);
        Assert.Contains("JobCommandHandler", names);
    }
}
