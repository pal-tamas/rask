using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK361's fix: an aggregate whose opener takes the generated request is declared partial.</summary>
public class RequestOpenerPartialCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public async Task The_fix_declares_the_aggregate_partial()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fleet;
            public sealed class Truck : Aggregate<Guid>
            {
                public string Plate { get; private set; } = "";
                public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RequestOpenerPartialAnalyzer(), new PartialUserCodeFixProvider(), "RASK361", source, "Rask.Data"));

        Assert.Contains("public sealed partial class Truck : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_declares_every_such_aggregate_partial_once()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fleet;
            public sealed class Truck : Aggregate<Guid>
            {
                public string Plate { get; private set; } = "";
                public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);
                public void Update(UpdateRequest r) => base.Update(r);
            }
            public sealed class Depot : Aggregate<Guid>
            {
                public string Name { get; private set; } = "";
                public void Update(UpdateRequest r) => base.Update(r);
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RequestOpenerPartialAnalyzer(), new PartialUserCodeFixProvider(), "RASK361", source, "Rask.Data"));

        Assert.Contains("public sealed partial class Truck : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class Depot : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("partial partial", fixed_, StringComparison.Ordinal);
    }
}
