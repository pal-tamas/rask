using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK349 quick-fix for a job handled as a command: <c>ICommandHandler&lt;TJob&gt;</c> becomes <c>IJobHandler&lt;TJob&gt;</c>.</summary>
public class JobCommandHandlerCodeFixTests
{
    private static readonly string[] Assemblies = ["Rask.Jobs", "Rask.Cqrs", "Rask.Wire", "Rask.Data"];

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new CqrsRetiredAnalyzer(), new JobCommandHandlerCodeFixProvider(), "RASK349", source, Assemblies);

    [Fact]
    public async Task The_fix_handles_the_job_with_IJobHandler()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            using Rask.Jobs;
            namespace Shop;
            public sealed record SendReceipt(int Order) : IJob;
            public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            """;

        var fixedSource = await Fix(source);

        Assert.Contains("public sealed class SendReceiptHandler : IJobHandler<SendReceipt>", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("ICommandHandler", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_keeps_the_answer_of_a_job_that_answers()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            using Rask.Jobs;
            namespace Shop;
            public sealed record AtPump(int Pump) : IJob<bool>;
            public sealed class AtPumpHandler : ICommandHandler<AtPump, bool>
            {
                public Task<bool> Handle(AtPump command) => Task.FromResult(true);
            }
            """;

        var fixedSource = await Fix(source);

        Assert.Contains("public sealed class AtPumpHandler : IJobHandler<AtPump, bool>", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_adds_the_using_IJobHandler_needs_to_a_file_that_has_none()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            namespace Shop;
            public sealed record SendReceipt(int Order) : Rask.Jobs.IJob;
            public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            """;

        var fixedSource = await Fix(source);

        Assert.Contains("using Rask.Jobs;", fixedSource, StringComparison.Ordinal);
        Assert.Contains(": IJobHandler<SendReceipt>", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_qualified_ICommandHandler_becomes_a_qualified_IJobHandler()
    {
        var source = """
            using System.Threading.Tasks;
            namespace Shop;
            public sealed record SendReceipt(int Order) : Rask.Jobs.IJob;
            public sealed class SendReceiptHandler : Rask.Cqrs.ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            """;

        var fixedSource = await Fix(source);

        Assert.Contains(": Rask.Jobs.IJobHandler<SendReceipt>", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("using Rask.Jobs;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_rewrites_every_job_handler_in_the_document()
    {
        var source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            using Rask.Jobs;
            namespace Shop;
            public sealed record SendReceipt(int Order) : IJob;
            public sealed record AtPump(int Pump) : IJob<bool>;
            public sealed record PlaceOrder(int Order) : ICommand;
            public sealed class SendReceiptHandler : ICommandHandler<SendReceipt>
            {
                public Task Handle(SendReceipt command) => Task.CompletedTask;
            }
            public sealed class AtPumpHandler : ICommandHandler<AtPump, bool>
            {
                public Task<bool> Handle(AtPump command) => Task.FromResult(true);
            }
            public sealed class PlaceOrderHandler : ICommandHandler<PlaceOrder>
            {
                public Task Handle(PlaceOrder command) => Task.CompletedTask;
            }
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new CqrsRetiredAnalyzer(), new JobCommandHandlerCodeFixProvider(), "RASK349", source, Assemblies);

        Assert.Contains("SendReceiptHandler : IJobHandler<SendReceipt>", fixedSource, StringComparison.Ordinal);
        Assert.Contains("AtPumpHandler : IJobHandler<AtPump, bool>", fixedSource, StringComparison.Ordinal);
        Assert.Contains("PlaceOrderHandler : ICommandHandler<PlaceOrder>", fixedSource, StringComparison.Ordinal);
    }
}
