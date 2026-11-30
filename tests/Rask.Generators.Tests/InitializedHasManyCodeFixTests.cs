using Rask.Batteries.Generators;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK201 quick-fix: children declared another way become <c>{ get; } = [];</c>.
/// </summary>
public class InitializedHasManyCodeFixTests
{
    private const string Casino = """
        using System;
        using Rask.Data;
        namespace Casino;
        public sealed class Chip : Entity<Guid>;
        public sealed class Card : Entity<Guid>;

        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new InitializedHasManyAnalyzer(), new InitializedHasManyCodeFixProvider(), "RASK201", source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

    private static Task<string> FixAll(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new InitializedHasManyAnalyzer(), new InitializedHasManyCodeFixProvider(), "RASK201", source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

    [Fact]
    public async Task The_fix_starts_the_children_with_an_empty_collection_expression_and_keeps_their_comments()
    {
        var source = Casino + """
            public sealed class Table : Aggregate<Guid>
            {
                /// <summary>The chips on the table.</summary>
                public HasMany<Chip> Chips { get; } = new(); // stacked by value

                public void Bet(Chip chip) => Chips.Add(chip);
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains(
            "    /// <summary>The chips on the table.</summary>\n    public HasMany<Chip> Chips { get; } = []; // stacked by value\n",
            fixed_.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.Contains("public sealed class Table : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("new()", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_takes_partial_off_a_HasMany_and_keeps_the_comment_of_a_declaration_with_no_other_modifier()
    {
        var source = Casino + """
            public static partial class Floor
            {
                public sealed partial class Pit : Aggregate<Guid>
                {
                    // the pit's chips
                    partial HasMany<Chip> Chips { get; } // by colour
                }
            }
            """;

        var fixed_ = (await Fix(source)).ReplaceLineEndings("\n");

        Assert.Contains("        // the pit's chips\n        HasMany<Chip> Chips { get; } = []; // by colour\n", fixed_, StringComparison.Ordinal);
        Assert.Empty(await CodeFixHarness.AnalyzerDiagnosticsAsync(new InitializedHasManyAnalyzer(), fixed_, "Rask.Data"));
    }

    [Fact]
    public async Task Fix_all_declares_every_HasMany_of_the_document_the_one_way()
    {
        var source = Casino + """
            public sealed class Table : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = new();
                public HasMany<Card> Cards { get; } = new HasMany<Card>();
            }

            public sealed partial class Shoe : Aggregate<Guid>
            {
                public partial HasMany<Card> Cards { get; }
            }
            """;

        var fixed_ = await FixAll(source);

        Assert.Contains("public HasMany<Chip> Chips { get; } = [];", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("public HasMany<Card> Cards { get; } = [];").Length - 1);
        Assert.DoesNotContain("partial HasMany", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("new", fixed_, StringComparison.Ordinal);
    }
}
