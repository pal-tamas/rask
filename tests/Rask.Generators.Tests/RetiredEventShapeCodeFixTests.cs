using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The fixes of RASK203 (OnDelete → On(XDeleted)), RASK204 (a handler class → On) and RASK208 (drop IBroadcasts).</summary>
public class RetiredEventShapeCodeFixTests
{
    [Fact]
    public async Task The_RASK204_fix_turns_a_durable_handler_class_into_a_static_On_taking_its_services()
    {
        const string source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            namespace Fuel;
            public sealed record ChipsChanged(int Driver) : IEvent;
            public interface IMatcher { Task Rematch(int driver); }
            public sealed class Rematch(IMatcher matcher) : IDurableHandler<ChipsChanged>
            {
                public Task Handle(ChipsChanged e) => matcher.Rematch(e.Driver);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new EventShapeAnalyzer(), new RetiredHandlerCodeFixProvider(), "RASK204", source, "Rask.Cqrs");

        Assert.Contains("public static class Rematch", fixed_, StringComparison.Ordinal);
        Assert.Contains("static Task On(ChipsChanged e, IMatcher matcher) => matcher.Rematch(e.Driver);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IDurableHandler", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK204_fix_makes_an_in_memory_handler_Immediate_and_reads_its_fields_as_parameters()
    {
        const string source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            namespace Fuel;
            public sealed record ChipsChanged(int Driver) : IEvent;
            public interface ICache { Task Forget(int driver); }
            public sealed class Forget : IEventHandler<ChipsChanged>
            {
                private readonly ICache _cache;
                public Forget(ICache cache) { _cache = cache; }
                public Task Handle(ChipsChanged e) => _cache.Forget(e.Driver);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new EventShapeAnalyzer(), new RetiredHandlerCodeFixProvider(), "RASK204", source, "Rask.Cqrs");

        Assert.Contains("[Immediate]", fixed_, StringComparison.Ordinal);
        Assert.Contains("static Task On(ChipsChanged e, ICache cache) => cache.Forget(e.Driver);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK204_fix_renames_a_components_Handle_to_On()
    {
        const string source = """
            using System.Threading.Tasks;
            using Rask.Cqrs;
            namespace Rask.Core { public abstract class Component { } }
            namespace Fuel
            {
                public sealed record ChipsChanged(int Driver) : IEvent;
                public sealed class ChipBoard : Rask.Core.Component, IEventHandler<ChipsChanged>
                {
                    public Task Handle(ChipsChanged e) => Task.CompletedTask;
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new EventShapeAnalyzer(), new RetiredHandlerCodeFixProvider(), "RASK204", source, "Rask.Cqrs");

        Assert.Contains("public sealed class ChipBoard : Rask.Core.Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("public Task On(ChipsChanged e) => Task.CompletedTask;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IEventHandler", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK203_fix_publishes_what_OnDelete_raised_from_the_row_as_it_was()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Linq;
            using Rask.Cqrs;
            using Rask.Data;
            namespace Fuel;
            public sealed record ChipsChanged(IReadOnlyList<string> Codes) : IEvent;
            public sealed class Driver : Aggregate<int>
            {
                public IReadOnlyList<string> Chips { get; private set; } = [];
                private void OnDelete() => Raise(new ChipsChanged([.. Chips.Select(c => c)]));
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new EventShapeAnalyzer(), new RetiredDeleteHookCodeFixProvider(), "RASK203", source, "Rask.Data", "Rask.Cqrs");

        Assert.Contains("static Task On(DriverDeleted e) => Dispatcher.Publish(new ChipsChanged(", fixed_, StringComparison.Ordinal);
        Assert.Contains("e.Was.Chips.Select(c => c)", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("OnDelete", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK208_fix_takes_the_retired_marker_off_the_base_list()
    {
        const string source = """
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<int>, IBroadcasts
            {
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new EventShapeAnalyzer(), new RetiredBroadcastsCodeFixProvider(), "RASK208", source, "Rask.Data");

        Assert.Contains("public sealed class Order : Aggregate<int>", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IBroadcasts", fixed_, StringComparison.Ordinal);
    }
}
