using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// An aggregate's hooks (Saving, Creating, Updating(changed), Deleting) are async so they may ask the store, and one that asks
// nothing yields with no await and no warning; a rule method under a retired name — Rules(), DeletionRules(), Validate(),
// ValidateDelete(), a value object's Rules() — is RASK203, and a retired IsNew / IsChanged(…) is RASK215.
public class RetiredRuleConventionAnalyzerTests
{
    private const string Voyage = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed class Voyage : Aggregate<System.Guid>, IDeletable
        {
            public bool Sealed { get; private set; }

            public int Berth { get; private set; }

            protected override async IAsyncEnumerable<Problem> Saving()
            {
                if (Sealed) yield return Problem.Whole("Sealed.");
            }

            protected override async IAsyncEnumerable<Problem> Creating()
            {
                if (Berth < 0) yield return Problem.At(Berth, "No berth below zero.");
            }

            protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
            {
                if (changed.Has(() => Berth) && changed.Was(() => Berth) > 0) yield return Problem.At(Berth, "Berthed.");
            }

            protected override async IAsyncEnumerable<Problem> Deleting()
            {
                if (Sealed) yield return Problem.Whole("Sealed.");
            }

        }
        """;

    [Fact]
    public void Every_hook_override_that_awaits_nothing_compiles_with_no_warning()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Voyage);

        var warnings = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity >= DiagnosticSeverity.Warning);

        Assert.Empty(warnings);
    }

    [Fact]
    public async Task A_Validate_and_a_ValidateDelete_are_RASK203_no_save_asks_any_more()
    {
        var source = Voyage
            .Replace("protected override async IAsyncEnumerable<Problem> Saving()", "private IEnumerable<Problem> Validate()", StringComparison.Ordinal)
            .Replace("protected override async IAsyncEnumerable<Problem> Deleting()", "private async IAsyncEnumerable<Problem> ValidateDelete()", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source);

        Assert.Equal(["Validate", "ValidateDelete"], diagnostics.Where(static d => d.Id == "RASK203").Select(static d => d.Flagged()).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public async Task A_Rules_and_a_DeletionRules_override_are_RASK203_naming_Saving_and_Deleting()
    {
        var source = Voyage
            .Replace("IAsyncEnumerable<Problem> Saving()", "IAsyncEnumerable<Problem> Rules()", StringComparison.Ordinal)
            .Replace("IAsyncEnumerable<Problem> Deleting()", "IAsyncEnumerable<Problem> DeletionRules()", StringComparison.Ordinal);

        var diagnostics = (await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source))
            .Where(static d => d.Id == "RASK203")
            .OrderBy(static d => d.Flagged(), StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["DeletionRules", "Rules"], diagnostics.Select(static d => d.Flagged()));
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Deleting()'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Saving()'", diagnostics[1].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_objects_Rules_override_is_RASK203_naming_Creating()
    {
        const string source = """
            using System.Collections.Generic;
            using Rask.Values;
            namespace Fleet;

            public sealed partial record Draught(decimal Metres) : Value
            {
                protected override IEnumerable<Problem> Rules()
                {
                    if (Metres < 0) yield return Problem.At(Metres, "Not below zero.");
                }
            }
            """;

        var diagnostic = Assert.Single(
            await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source), static d => d.Id == "RASK203");

        Assert.Equal("Rules", diagnostic.Flagged());
        Assert.Contains("'protected override IEnumerable<Problem> Creating()'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_IsNew_or_an_IsChanged_left_in_an_aggregate_is_RASK215_pointing_at_the_hooks()
    {
        var source = Voyage.Replace("if (Berth < 0)", "if (IsNew && IsChanged(() => Berth))", StringComparison.Ordinal);

        var diagnostics = (await ModelStateAnalyzerHarness.RunAsync(new RetiredChangeQuestionAnalyzer(), source))
            .Where(static d => d.Id == "RASK215")
            .ToList();

        Assert.Equal(["IsNew", "IsChanged"], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, static d => Assert.Contains("'Updating(Changes changed)'", d.GetMessage(), StringComparison.Ordinal));
    }
}
