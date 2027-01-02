using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK365: a stamp's setter taken off.</summary>
public class StampSetterCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static async Task<string> Fix(string source) =>
        Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new StampSetterAnalyzer(), new StampSetterCodeFixProvider(), "RASK365", source, "Rask.Data"));

    [Fact]
    public async Task A_stamp_with_a_setter_is_declared_get_only()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Moment CreatedAt { get; private set; }
                public Moment UpdatedAt { get; }
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains("public Moment CreatedAt { get; }\n", fixed_, StringComparison.Ordinal);
    }
}
