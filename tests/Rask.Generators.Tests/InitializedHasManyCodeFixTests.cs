using Rask.Batteries.Generators;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK201 quick-fix (children started by hand become the partial form Rask completes) and the RASK194 one that
///     makes the class around a partial BelongsTo or HasMany partial.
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
    public async Task The_fix_declares_the_children_partial_and_makes_the_class_partial()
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

        Assert.Contains("public sealed partial class Table : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains(
            "    /// <summary>The chips on the table.</summary>\n    public partial HasMany<Chip> Chips { get; } // stacked by value\n",
            fixed_.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("new()", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_keeps_the_comment_of_a_declaration_with_no_modifier_and_reopens_every_type_around_it()
    {
        var source = Casino + """
            public static class Floor
            {
                public sealed class Pit : Aggregate<Guid>
                {
                    // the pit's chips
                    HasMany<Chip> Chips { get; } = [];
                }
            }
            """;

        var fixed_ = (await Fix(source)).ReplaceLineEndings("\n");

        Assert.Contains("public static partial class Floor", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class Pit : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains("        // the pit's chips\n        partial HasMany<Chip> Chips { get; }\n", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_declares_every_HasMany_of_the_document_and_makes_each_class_partial_once()
    {
        var source = Casino + """
            public sealed class Table : Aggregate<Guid>
            {
                public HasMany<Chip> Chips { get; } = new();
                public HasMany<Card> Cards { get; } = new HasMany<Card>();
            }

            public sealed partial class Shoe : Aggregate<Guid>
            {
                public HasMany<Card> Cards { get; } = [];
            }
            """;

        var fixed_ = await FixAll(source);

        Assert.Contains("public sealed partial class Table : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains("public partial HasMany<Chip> Chips { get; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class Shoe : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("public partial HasMany<Card> Cards { get; }").Length - 1);
        Assert.DoesNotContain("partial partial", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain(" = ", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK194_fix_makes_the_class_around_a_partial_HasMany_partial()
    {
        var source = Casino + """
            public sealed class Table : Aggregate<Guid>
            {
                public partial HasMany<Chip> Chips { get; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyGeneratorFixAsync(new HasManyGenerator(), new PartialHolderCodeFixProvider(), "RASK194", source, "Rask.Data");

        Assert.Contains("public sealed partial class Table : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains("public partial HasMany<Chip> Chips { get; }", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK194_fix_makes_the_class_around_a_partial_BelongsTo_partial()
    {
        var source = Casino + """
            public sealed class Dealer : Aggregate<Guid>;
            public sealed class Shift : Aggregate<Guid>
            {
                public partial BelongsTo<Dealer>? Dealer { get; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyGeneratorFixAsync(new BelongsToGenerator(), new PartialHolderCodeFixProvider(), "RASK194", source, "Rask.Data");

        Assert.Contains("public sealed partial class Shift : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK194_fix_is_withheld_where_the_class_is_partial_already()
    {
        var source = Casino + """
            public sealed partial class Table : Aggregate<Guid>
            {
                public partial HasMany<Chip> Chips { get; set; }
            }
            """;

        var offered = await CodeFixHarness.IsGeneratorFixOfferedAsync(new HasManyGenerator(), new PartialHolderCodeFixProvider(), "RASK194", source, "Rask.Data");

        Assert.False(offered);
    }
}
