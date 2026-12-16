using Rask.Batteries.Generators;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK376's fix: the aggregate holding a <c>ReferencesMany</c> is declared partial, where the set's row is generated.</summary>
public class ReferencesManyPartialCodeFixTests
{
    private const string Cards = """
        using System;
        using Rask.Data;
        namespace Fuel;
        public sealed class Card : Aggregate<int>;

        """;

    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public async Task The_fix_declares_the_owner_of_a_set_partial()
    {
        var source = Cards + """
            public sealed class Report : Aggregate<int>
            {
                public ReferencesMany<Card> Cards { get; } = [];
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyGeneratorFixAsync(
            new ReferencesManyGenerator(), new PartialUserCodeFixProvider(), "RASK376", source, "Rask.Data"));

        Assert.Contains("public sealed partial class Report : Aggregate<int>\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("public ReferencesMany<Card> Cards { get; } = [];", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_is_withheld_where_the_owner_is_partial_and_the_declaration_is_what_is_refused()
    {
        var source = Cards + """
            public sealed partial class Report : Aggregate<int>
            {
                public ReferencesMany<Card> Cards { get; set; } = [];
            }
            """;

        var offered = await CodeFixHarness.IsGeneratorFixOfferedAsync(
            new ReferencesManyGenerator(), new PartialUserCodeFixProvider(), "RASK376", source, "Rask.Data");

        Assert.False(offered);
    }
}
