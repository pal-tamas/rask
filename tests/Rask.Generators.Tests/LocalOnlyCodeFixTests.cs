using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK349 quick-fix for a retired <c>[LocalOnly]</c>: the attribute is deleted, and nothing else changes.</summary>
public class LocalOnlyCodeFixTests
{
    private static readonly string[] Assemblies = ["Rask.Cqrs", "Rask.Wire"];

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new CqrsRetiredAnalyzer(), new LocalOnlyCodeFixProvider(), "RASK349", source, Assemblies);

    [Fact]
    public async Task The_fix_deletes_an_attribute_list_that_held_only_LocalOnly()
    {
        var source = """
            using Rask.Cqrs;
            namespace Shop;
            /// <summary>An order was placed.</summary>
            [LocalOnly]
            public sealed record OrderPlaced(int Id) : IEvent;
            """;

        var fixedSource = await Fix(source);

        Assert.DoesNotContain("LocalOnly", fixedSource, StringComparison.Ordinal);
        Assert.Contains("/// <summary>An order was placed.</summary>\npublic sealed record OrderPlaced(int Id) : IEvent;", fixedSource.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_keeps_the_other_attributes_of_the_list()
    {
        var source = """
            using System;
            using Rask.Cqrs;
            namespace Shop;
            [Serializable, LocalOnly]
            public sealed record OrderPlaced(int Id) : IEvent;
            """;

        var fixedSource = await Fix(source);

        Assert.Contains("[Serializable]", fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("LocalOnly", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_deletes_the_long_form_too_and_leaves_a_later_list_alone()
    {
        var source = """
            using System;
            using Rask.Cqrs;
            namespace Shop;
            [Serializable]
            [Rask.Cqrs.LocalOnlyAttribute]
            public sealed record OrderPlaced(int Id) : IEvent;
            """;

        var fixedSource = await Fix(source);

        Assert.Contains("[Serializable]\npublic sealed record OrderPlaced", fixedSource.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("LocalOnly", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_deletes_every_LocalOnly_in_the_document()
    {
        var source = """
            using Rask.Cqrs;
            namespace Shop;
            [LocalOnly]
            public sealed record OrderPlaced(int Id) : IEvent;
            [LocalOnly]
            public sealed record OrderShipped(int Id) : IEvent;
            """;

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new CqrsRetiredAnalyzer(), new LocalOnlyCodeFixProvider(), "RASK349", source, Assemblies);

        Assert.DoesNotContain("LocalOnly", fixedSource, StringComparison.Ordinal);
        Assert.Contains("public sealed record OrderShipped(int Id) : IEvent;", fixedSource, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_job_handled_as_a_command_is_not_this_fixs_to_rewrite()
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

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new CqrsRetiredAnalyzer(), new LocalOnlyCodeFixProvider(), "RASK349", source, "Rask.Jobs", "Rask.Cqrs", "Rask.Wire", "Rask.Data");

        Assert.False(offered);
    }
}
