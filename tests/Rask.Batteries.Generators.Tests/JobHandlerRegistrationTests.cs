namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Every <c>IJobHandler&lt;TJob&gt;</c> is registered with <c>Rask.Jobs.JobRegistry</c> by <see cref="JobRegistryGenerator" />
///     — its invoker, its DI registration, what its <c>[Authorize]</c> asks — so the processor runs a job with no dispatcher.
///     One handler per job (RASK028); one the generated file cannot name or build is skipped (RASK029).
/// </summary>
public sealed class JobHandlerRegistrationTests
{
    private const string Preamble = """
        using System.Threading.Tasks;
        using Rask.Jobs;
        namespace Demo;
        public sealed record SendReceipt(int OrderId) : IJob;
        public sealed record AtStand(int Stand) : IJob<bool>;
        """;

    [Fact]
    public void A_job_handler_is_registered_with_the_job_registry()
    {
        var run = Run(Preamble + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Jobs.JobRegistry.Handler<global::Demo.SendReceipt, global::Demo.SendReceiptHandler>(),", source, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Jobs.JobRegistry.Replace(typeof(__RaskJobHandlers), ", source, StringComparison.Ordinal);
        Assert.Contains("PublicConstructors, typeof(global::Demo.SendReceiptHandler))]", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask.GeneratedDispatch", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_job_handler_that_answers_is_registered_with_its_answer()
    {
        var run = Run(Preamble + """
            public sealed class AtStandHandler : IJobHandler<AtStand, bool>
            {
                public Task<bool> Handle(AtStand job) => Task.FromResult(true);
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Jobs.JobRegistry.Handler<global::Demo.AtStand, bool, global::Demo.AtStandHandler>(),", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_job_handler_written_explicitly_still_compiles_with_its_registration()
    {
        var run = Run(Preamble + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                Task IJobHandler<SendReceipt>.Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Demo.SendReceiptHandler>(),", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_job_handler_is_no_command_handler_to_the_request_dispatch_table()
    {
        var source = Preamble + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """;

        var run = GeneratorHarness.Run(source, new CqrsDispatchGenerator(), "Rask.Core", "Rask.Jobs", "Microsoft.Extensions.DependencyInjection.Abstractions");

        Assert.False(run.HasGeneratedSource("__RaskCqrsRegistry"));
    }

    [Fact]
    public void Two_handlers_of_one_job_are_ambiguous_on_each()
    {
        var run = Run(Preamble + """
            public sealed class NewHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            public sealed class OldHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var ambiguous = run.Diagnostics.Where(d => d.Id == "RASK028").ToList();

        Assert.Equal(2, ambiguous.Count);
        Assert.All(ambiguous, d => Assert.Contains("global::Demo.SendReceipt", d.GetMessage(), StringComparison.Ordinal));
        Assert.Single(Registrations(run.GeneratedSource("__RaskJobHandlers")));
    }

    [Fact]
    public void A_handler_split_across_partials_is_one_handler()
    {
        var run = Run(Preamble + """
            public sealed partial class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            public sealed partial class SendReceiptHandler : System.IDisposable
            {
                public void Dispose() { }
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK028");
        Assert.Single(Registrations(source));
    }

    [Fact]
    public void A_handler_with_no_public_constructor_is_skipped_with_a_warning()
    {
        var run = Run(Preamble + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                private SendReceiptHandler() { }
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            public sealed class AtStandHandler : IJobHandler<AtStand, bool>
            {
                public Task<bool> Handle(AtStand job) => Task.FromResult(true);
            }
            """);

        var skipped = Assert.Single(run.Diagnostics, d => d.Id == "RASK029");

        Assert.Contains("has no public constructor", skipped.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain("SendReceiptHandler>()", run.GeneratedSource("__RaskJobHandlers"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_open_generic_handler_is_skipped_with_a_warning()
    {
        var run = Run(Preamble + """
            public sealed class AnyHandler<T> : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var skipped = Assert.Single(run.Diagnostics, d => d.Id == "RASK029");

        Assert.Contains("open generic", skipped.GetMessage(), StringComparison.Ordinal);
        Assert.False(run.HasGeneratedSource("__RaskJobHandlers"));
    }

    [Fact]
    public void What_a_handlers_Authorize_asks_is_registered_for_the_work_board()
    {
        var run = Run(Preamble + """
            [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
            public sealed class AuthorizeAttribute : System.Attribute { public string? Roles { get; set; } public string? Policy { get; set; } }
            [Authorize(Roles = "loader")]
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            public sealed class AtStandHandler : IJobHandler<AtStand, bool>
            {
                public Task<bool> Handle(AtStand job) => Task.FromResult(true);
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "(typeof(global::Demo.SendReceipt), new global::Rask.Jobs.RequestAuthorization(new string[] { \"loader\" }, new string[] {  })),",
            source,
            StringComparison.Ordinal);
        Assert.DoesNotContain("(typeof(global::Demo.AtStand), new global::Rask.Jobs.RequestAuthorization", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Authorize_on_Handle_is_reported_as_unread()
    {
        var run = Run(Preamble + """
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Method, AllowMultiple = true)]
            public sealed class AuthorizeAttribute : System.Attribute { public string? Roles { get; set; } }
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                [Authorize(Roles = "loader")]
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var unread = Assert.Single(run.Diagnostics, d => d.Id == "RASK101");

        Assert.Contains("SendReceiptHandler.Handle", unread.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_handlers_class_is_the_one_the_hot_reload_coordinator_refreshes()
    {
        var run = Run(Preamble + """
            public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
            {
                public Task Handle(SendReceipt job) => Task.CompletedTask;
            }
            """);

        var source = run.GeneratedSource("__RaskJobHandlers");

        Assert.Contains("namespace Rask.Jobs.Generated", source, StringComparison.Ordinal);
        Assert.Contains("internal static class __RaskJobHandlers", source, StringComparison.Ordinal);
        Assert.Contains("internal static void RefreshAll()", source, StringComparison.Ordinal);
        Assert.Contains("internal static void Init() => RefreshAll();", source, StringComparison.Ordinal);
    }

    [Fact]
    public void No_handlers_emit_no_handlers_class()
    {
        var run = Run(Preamble);

        var emitted = run.HasGeneratedSource("__RaskJobHandlers");

        Assert.False(emitted);
    }

    private static IEnumerable<string> Registrations(string source) =>
        source.Split('\n').Where(static l => l.Contains("global::Rask.Jobs.JobRegistry.Handler<", StringComparison.Ordinal));

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            new JobRegistryGenerator(),
            "Rask.Jobs",
            "Rask.Core",
            "Microsoft.Extensions.DependencyInjection.Abstractions");
}
