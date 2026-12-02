using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK203: a rule method under a retired name made the hook Rask asks — Saving(), Deleting(), a value object's
///     Creating() — and an aggregate's Rules() that asks IsNew or IsChanged(…) split into Creating() and Updating(changed).
/// </summary>
public class RuleOverrideCodeFixTests
{
    private static string Source(string members) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;
        public sealed class Supply : Aggregate<Guid>, IDeletable
        {
            public int Litres { get; private set; }
            public int? HeldBy { get; private set; }
        {{members}}
        }
        """;

    [Fact]
    public async Task A_sync_Validate_becomes_the_async_Saving_override_with_its_body_kept()
    {
        var source = Source("""
                private IEnumerable<Problem> Validate()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Litres < 0) yield return Problem.At(Litres, \"Not below zero.\");", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Validate", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_async_ValidateDelete_becomes_the_Deleting_override()
    {
        var source = Source("""
                private async IAsyncEnumerable<Problem> ValidateDelete()
                {
                    await Task.Yield();
                    if (Litres > 0) yield return Problem.Whole("Empty it first.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Deleting()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Litres > 0) yield return Problem.Whole(\"Empty it first.\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Rules_and_a_DeletionRules_override_become_Saving_and_Deleting()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> DeletionRules()
                {
                    if (HeldBy is not null) yield return Problem.Whole("Held.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Deleting()", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("DeletionRules", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rules_asking_IsNew_and_IsChanged_is_split_into_Saving_Creating_and_Updating()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                    if (IsNew && HeldBy is not null)
                    {
                        yield return Problem.Whole("A new supply is held by nothing.");
                    }

                    if (!IsNew && HeldBy is not null && IsChanged(except: () => HeldBy))
                    {
                        yield return Problem.Whole("Held: it cannot change.");
                    }
                }
            """);

        var fixed_ = await FixAsync(source);

        var saving = Between(fixed_, "Saving()", "Creating()");
        var creating = Between(fixed_, "Creating()", "Updating(Changes changed)");
        var updating = Between(fixed_, "Updating(Changes changed)", null);
        Assert.Contains("if (Litres < 0) yield return Problem.At(Litres, \"Not below zero.\");", saving, StringComparison.Ordinal);
        Assert.Contains("if (HeldBy is not null)", creating, StringComparison.Ordinal);
        Assert.Contains("A new supply is held by nothing.", creating, StringComparison.Ordinal);
        Assert.Contains("if (HeldBy is not null && changed.AnyExcept(() => HeldBy))", updating, StringComparison.Ordinal);
        Assert.Contains("Held: it cannot change.", updating, StringComparison.Ordinal);
        Assert.DoesNotContain("IsNew", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IsChanged", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_IsChanged_rule_goes_to_Creating_without_the_question_and_to_Updating_asked_of_changed()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (IsChanged(() => Litres, () => HeldBy) && Litres > 100)
                    {
                        yield return Problem.At(Litres, "Too much.");
                    }
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.DoesNotContain("Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Litres > 100)", Between(fixed_, "Creating()", "Updating(Changes changed)"), StringComparison.Ordinal);
        Assert.Contains(
            "if ((changed.Has(() => Litres) || changed.Has(() => HeldBy)) && Litres > 100)",
            Between(fixed_, "Updating(Changes changed)", null),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_IsNew_the_fix_cannot_move_is_kept_in_Saving_for_RASK215()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    var fresh = IsNew;
                    if (fresh) yield return Problem.Whole("New.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("var fresh = IsNew;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Creating()", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_objects_Rules_becomes_Creating_and_stays_synchronous()
    {
        const string source = """
            using System.Collections.Generic;
            using Rask.Values;
            namespace Shop;
            public sealed partial record Draught(decimal Metres) : Value
            {
                protected override IEnumerable<Problem> Rules()
                {
                    if (Metres < 0) yield return Problem.At(Metres, "Not below zero.");
                }
            }
            """;

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override IEnumerable<Problem> Creating()", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Rules()", fixed_, StringComparison.Ordinal);
    }

    private static Task<string> FixAsync(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredRuleConventionAnalyzer(), new RuleOverrideCodeFixProvider(), "RASK203", source, "Rask.Data", "Rask.Core");

    // The text of the hook named `from`, up to the next hook (or the end).
    private static string Between(string text, string from, string? to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(start >= 0, from + " is missing");
        var end = to is null ? text.Length : text.IndexOf(to, start, StringComparison.Ordinal);
        return text[start..(end < 0 ? text.Length : end)];
    }
}
