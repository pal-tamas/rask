using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK203: a rule method under a retired name made the hook Rask asks — Saving(), Updating(Changes changed), Deleting() —
///     a ChangeRules()'s IsChanged(…) asked of changed, and a Rules() that asks IsNew or IsChanged(…) split into Saving(),
///     Creating() and Updating(changed) where that is mechanical.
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
        public sealed class Supply : Aggregate<Guid>
        {
            public int Litres { get; private set; }
            public int? HeldBy { get; private set; }
        {{members}}
        }
        """;

    private static string Child(string members) => $$"""
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;
        public sealed class Part : Entity<Guid>
        {
            public int Litres { get; private set; }
            public bool Distributed { get; private set; }
        {{members}}

            public new void Delete() => base.Delete();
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
    public async Task A_Rules_override_that_asks_no_question_of_the_save_becomes_Saving_as_it_is()
    {
        var source = Source("""
                /// <summary>Never below zero.</summary>
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("    /// <summary>Never below zero.</summary>\n    protected override async IAsyncEnumerable<Problem> Saving()", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("Rules", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_retired_deletion_rule_override_becomes_the_hook_every_delete_asks()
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
    public async Task A_childs_ChangeRules_becomes_Updating_told_changed_and_its_IsChanged_is_asked_of_changed()
    {
        var source = Child("""
                protected override async IAsyncEnumerable<Problem> ChangeRules()
                {
                    if (Distributed && IsChanged(except: () => Distributed)) yield return Problem.Whole("Distributed.");
                    if (IsChanged(() => Litres, () => Distributed)) yield return Problem.Whole("Either.");
                    if (!IsChanged(() => Litres)) yield break;
                    if (IsChanged()) yield return Problem.Whole("Anything.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Updating(Changes changed)", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Distributed && changed.AnyExcept(() => Distributed))", fixed_, StringComparison.Ordinal);
        Assert.Contains("if ((changed.Has(() => Litres) || changed.Has(() => Distributed)))", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (!changed.Has(() => Litres)) yield break;", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (changed.AnyExcept())", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IsChanged", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("ChangeRules", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ChangeRules_whose_IsChanged_is_the_entitys_own_is_only_renamed()
    {
        var source = Child("""
                private bool IsChanged(Func<int> member) => member() > 0;

                protected override async IAsyncEnumerable<Problem> ChangeRules()
                {
                    if (IsChanged(() => Litres)) yield return Problem.Whole("Own.");
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Updating(Changes changed)", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (IsChanged(() => Litres))", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rule_set_that_asks_whether_the_row_is_new_or_changed_is_split_into_one_hook_per_path()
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
    public async Task An_if_else_on_IsNew_sends_each_branch_to_its_own_hook()
    {
        var source = Child("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (IsNew)
                    {
                        if (Distributed) yield return Problem.Whole("A new part is not distributed.");
                    }
                    else
                    {
                        if (Litres == 0) yield return Problem.At(Litres, "A stored part keeps some.");
                    }
                }
            """);

        var fixed_ = await FixAsync(source);

        Assert.DoesNotContain("Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("A new part is not distributed.", Between(fixed_, "Creating()", "Updating(Changes changed)"), StringComparison.Ordinal);
        Assert.Contains("A stored part keeps some.", Between(fixed_, "Updating(Changes changed)", null), StringComparison.Ordinal);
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
    public async Task An_IsNew_the_fix_cannot_move_is_kept_in_Saving_for_RASK230()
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
    public async Task A_Rules_beside_a_ChangeRules_is_not_split_so_no_second_Updating_is_written()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (!IsNew && Litres > 100) yield return Problem.At(Litres, "Too much.");
                }

                protected override async IAsyncEnumerable<Problem> ChangeRules()
                {
                    if (HeldBy is not null) yield return Problem.Whole("Held.");
                }
            """);

        var fixed_ = await FixAllAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (!IsNew && Litres > 100)", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("Updating(Changes changed)").Length);
    }

    [Fact]
    public async Task Fix_all_moves_every_old_name_of_an_aggregate_at_once()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                }

                protected override async IAsyncEnumerable<Problem> ChangeRules()
                {
                    if (HeldBy is not null && IsChanged(except: () => HeldBy)) yield return Problem.Whole("Held.");
                }

                protected override async IAsyncEnumerable<Problem> DeletionRules()
                {
                    if (HeldBy is not null) yield return Problem.Whole("Held.");
                }
            """);

        var fixed_ = await FixAllAsync(source);

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Saving()", fixed_, StringComparison.Ordinal);
        Assert.Contains("protected override async IAsyncEnumerable<Problem> Updating(Changes changed)", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (HeldBy is not null && changed.AnyExcept(() => HeldBy))", fixed_, StringComparison.Ordinal);
        Assert.Contains("protected override async IAsyncEnumerable<Problem> Deleting()", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Rules()", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IsChanged", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_moves_the_older_Validate_and_ValidateDelete_and_a_childs_hooks_together()
    {
        var source = Source("""
                private IEnumerable<Problem> Validate()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                }

                private IEnumerable<Problem> ValidateDelete()
                {
                    if (HeldBy is not null) yield return Problem.Whole("Held.");
                }
            """) + """

            public sealed class Line : Entity<Guid>
            {
                public int Litres { get; private set; }

                protected override async IAsyncEnumerable<Problem> Rules() { if (Litres < 0) yield return Problem.At(Litres, "No."); }

                protected override async IAsyncEnumerable<Problem> DeletionRules() { if (Litres > 0) yield return Problem.Whole("Full."); }
            }
            """;

        var fixed_ = await FixAllAsync(source);

        Assert.Equal(3, fixed_.Split("protected override async IAsyncEnumerable<Problem> Saving()").Length);
        Assert.Equal(3, fixed_.Split("protected override async IAsyncEnumerable<Problem> Deleting()").Length);
        Assert.DoesNotContain("Validate", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Rules()", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fixed_source_has_no_RASK203_left()
    {
        var source = Source("""
                protected override async IAsyncEnumerable<Problem> Rules()
                {
                    if (IsNew && HeldBy is not null) yield return Problem.Whole("New and held.");
                }

                protected override async IAsyncEnumerable<Problem> DeletionRules() { yield break; }
            """);

        var fixed_ = await FixAllAsync(source);
        var left = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredRuleConventionAnalyzer(), fixed_, "Rask.Data", "Rask.Core");

        Assert.DoesNotContain(left, static d => d.Id == "RASK203");
    }

    private static Task<string> FixAsync(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredRuleConventionAnalyzer(), new RuleOverrideCodeFixProvider(), "RASK203", source, "Rask.Data", "Rask.Core");

    private static Task<string> FixAllAsync(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(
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
