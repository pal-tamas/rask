using System.Globalization;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     An aggregate's <c>static Task On(E e)</c> is a durable handler of <c>E</c>: the generator registers it from a
///     <c>file</c> class beside the aggregate through an <c>[UnsafeAccessor]</c> (so <c>On</c> stays private, and the
///     aggregate needs no <c>partial</c>), and refuses an <c>On</c> of the wrong shape (RASK179) or
///     on an aggregate it cannot add to (RASK191).
/// </summary>
public class EventHandlerGeneratorTests
{
    private const string Fuelings = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Cqrs;
        using Rask.Data;
        namespace Fuel;

        public sealed record DriverChipsChanged(IReadOnlyList<string> Codes) : IEvent;

        public sealed record VehicleChipsChanged(IReadOnlyList<string> Codes) : IEvent;

        public sealed partial class Fueling : Aggregate<int>
        {
            public string DriverChip { get; private set; } = "";

            static Task On(DriverChipsChanged e) => Task.CompletedTask;
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(source, [new EventHandlerGenerator()], "Rask.Data", "Rask.Cqrs", "Rask.Jobs", "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Messages(GeneratorRun run, string id) =>
        run.Diagnostics.Where(d => d.Id == id).Select(static d => d.GetMessage(CultureInfo.InvariantCulture));

    [Fact]
    public void A_static_On_of_an_event_is_registered_as_the_aggregates_durable_handler_of_it()
    {
        var run = Run(Fuelings);

        var registration = run.GeneratedSource("Fuel.Fueling.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("file static class __FuelingOnRegistration", registration, StringComparison.Ordinal);
        Assert.Contains("UnsafeAccessorKind.StaticMethod, Name = \"On\")]", registration, StringComparison.Ordinal);
        Assert.Contains("private static extern global::System.Threading.Tasks.Task __On0(global::Fuel.Fueling? aggregate, global::Fuel.DriverChipsChanged e);", registration, StringComparison.Ordinal);
        Assert.Contains("ReplaceDurableHandlers(typeof(global::Fuel.Fueling)", registration, StringComparison.Ordinal);
        Assert.Contains("(typeof(global::Fuel.DriverChipsChanged), typeof(global::Fuel.Fueling),", registration, StringComparison.Ordinal);
        Assert.Contains(
            "AggregateEvents.Handle(provider, typeof(global::Fuel.Fueling), (global::Fuel.DriverChipsChanged)e, ev => __On0(null, ev), ct)",
            registration,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Every_event_the_aggregate_handles_is_one_registration_of_the_same_class()
    {
        var run = Run(Fuelings.Replace(
            "static Task On(DriverChipsChanged e) => Task.CompletedTask;",
            "static Task On(DriverChipsChanged e) => Task.CompletedTask;\n    static Task On(VehicleChipsChanged e) => Task.CompletedTask;",
            StringComparison.Ordinal));

        var registration = run.GeneratedSource("Fuel.Fueling.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("typeof(global::Fuel.DriverChipsChanged)", registration, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Fuel.VehicleChipsChanged)", registration, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Task On(DriverChipsChanged e) => Task.CompletedTask;", "is not static")]
    [InlineData("static void On(DriverChipsChanged e) { }", "returns 'void', not Task")]
    [InlineData("static Task On(string code) => Task.CompletedTask;", "takes 'string', which is not an IEvent")]
    [InlineData("static Task On(DriverChipsChanged e, int n) => Task.CompletedTask;", "takes 'int' after the event, which no service is")]
    public void An_On_of_another_shape_is_refused_saying_what_it_is(string declaration, string refusal)
    {
        var run = Run(Fuelings.Replace("static Task On(DriverChipsChanged e) => Task.CompletedTask;", declaration, StringComparison.Ordinal));

        var messages = Messages(run, "RASK179");

        Assert.Contains(messages, m => m.Contains(refusal, StringComparison.Ordinal));
        Assert.False(run.HasGeneratedSource("Fuel.Fueling.On"));
    }

    [Fact]
    public void An_aggregate_that_is_not_partial_is_registered_all_the_same()
    {
        var run = Run(Fuelings.Replace("sealed partial class Fueling", "sealed class Fueling", StringComparison.Ordinal));

        var registration = run.GeneratedSource("Fuel.Fueling.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Messages(run, "RASK191"));
        Assert.Contains("ReplaceDurableHandlers(typeof(global::Fuel.Fueling)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_factory_named_On_that_builds_the_aggregate_is_left_alone()
    {
        var run = Run(Fuelings.Replace(
            "static Task On(DriverChipsChanged e) => Task.CompletedTask;",
            "public static Fueling On(string chip) => new() { DriverChip = chip };",
            StringComparison.Ordinal));

        var generated = run.HasGeneratedSource("Fuel.Fueling.On");

        Assert.False(generated);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK179" or "RASK191");
    }

    [Fact]
    public void A_method_named_On_outside_an_aggregate_is_left_alone()
    {
        var run = Run(Fuelings.Replace("public sealed partial class Fueling : Aggregate<int>", "public sealed partial class Fueling", StringComparison.Ordinal));

        var generated = run.HasGeneratedSource("Fuel.Fueling.On");

        Assert.False(generated);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK179" or "RASK191");
    }

    [Fact]
    public void The_parameters_after_the_event_are_services_resolved_per_call()
    {
        var run = Run(Fuelings.Replace(
            "static Task On(DriverChipsChanged e) => Task.CompletedTask;",
            "static Task On(DriverChipsChanged e, IChipLog log, System.Threading.CancellationToken ct) => Task.CompletedTask;",
            StringComparison.Ordinal) + "\npublic interface IChipLog;");

        var registration = run.GeneratedSource("Fuel.Fueling.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ev => __On0(null, ev, global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Fuel.IChipLog>(provider), ct)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_static_class_declares_handlers_of_side_effects()
    {
        var run = Run(Fuelings + """

            public static class ChipMail
            {
                static Task On(DriverChipsChanged e, IChipLog log) => Task.CompletedTask;
            }

            public interface IChipLog;
            """);

        var registration = run.GeneratedSource("Fuel.ChipMail.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ReplaceDurableHandlers(typeof(global::Fuel.ChipMail)", registration, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.CompilerServices.UnsafeAccessorType(\"Fuel.ChipMail, ", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void Immediate_runs_in_memory_and_Job_hands_to_a_job()
    {
        var run = Run(Fuelings.Replace("using Rask.Data;", "using Rask.Data;\nusing Rask.Jobs;", StringComparison.Ordinal) + """

            public static class ChipWork
            {
                [Immediate] static Task On(DriverChipsChanged e) => Task.CompletedTask;

                [Job(Lane = "chips", UnlessWaiting = nameof(VehicleChipsChanged.Codes), Uninterruptible = true)]
                static Task On(VehicleChipsChanged e) => Task.CompletedTask;
            }
            """);

        var registration = run.GeneratedSource("Fuel.ChipWork.On");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ReplaceImmediateHandlers(typeof(global::Fuel.ChipWork)", registration, StringComparison.Ordinal);
        Assert.Contains("ReplaceDurableHandlers(typeof(global::Fuel.ChipWork)", registration, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Jobs.JobRegistry.DeclareJob(typeof(global::Fuel.ChipWork), typeof(global::Fuel.VehicleChipsChanged), new global::Rask.Jobs.JobRoute(static _ => \"chips\", false,", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_components_On_is_heard_on_every_open_page_that_has_it()
    {
        var run = Run("""
            using Rask.Cqrs;
            namespace Rask.Core { public abstract class Component { } }
            namespace Fuel
            {
                public sealed record DriverChipsChanged(int Driver) : IEvent;
                public sealed class ChipBoard : Rask.Core.Component
                {
                    private void On(DriverChipsChanged e) { }
                }
            }
            """);

        var registration = run.GeneratedSource("Fuel.ChipBoard.On");

        Assert.Contains("ReplaceListeners(typeof(global::Fuel.ChipBoard)", registration, StringComparison.Ordinal);
        Assert.Contains("UnsafeAccessorKind.Method, Name = \"On\")]", registration, StringComparison.Ordinal);
        Assert.Contains("return global::System.Threading.Tasks.Task.CompletedTask;", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void An_On_of_a_lifecycle_event_this_compilation_generates_is_registered()
    {
        var run = Run(Fuelings + """

            public static class FuelingWatch
            {
                static Task On(FuelingCreated e) => Task.CompletedTask;
            }
            """);

        var registration = run.GeneratedSource("Fuel.FuelingWatch.On");

        Assert.Contains("(typeof(global::Fuel.FuelingCreated), typeof(global::Fuel.FuelingWatch),", registration, StringComparison.Ordinal);
    }
}
