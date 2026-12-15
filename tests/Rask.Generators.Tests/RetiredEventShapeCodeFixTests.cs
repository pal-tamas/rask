using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The fix of RASK208 (drop IBroadcasts).</summary>
public class RetiredEventShapeCodeFixTests
{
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
