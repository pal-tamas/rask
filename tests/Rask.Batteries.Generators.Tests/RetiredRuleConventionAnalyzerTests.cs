using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// An aggregate's Rules() and DeletionRules() are async so they may ask the store, and one that asks nothing yields with no
// await and no warning; a Validate() or ValidateDelete() found by its name is RASK203, asked by no save.
public class RetiredRuleConventionAnalyzerTests
{
    private const string Voyage = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed class Voyage : Aggregate<System.Guid>
        {
            public bool Sealed { get; private set; }

            protected override async IAsyncEnumerable<Problem> Rules()
            {
                if (Sealed) yield return Problem.Whole("Sealed.");
            }

            protected override async IAsyncEnumerable<Problem> DeletionRules()
            {
                if (Sealed) yield return Problem.Whole("Sealed.");
            }


            public new void Delete() => base.Delete();
        }
        """;

    [Fact]
    public void A_Rules_or_DeletionRules_override_that_awaits_nothing_compiles_with_no_warning()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Voyage);

        var warnings = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity >= DiagnosticSeverity.Warning);

        Assert.Empty(warnings);
    }

    [Fact]
    public async Task A_Validate_and_a_ValidateDelete_are_RASK203_no_save_asks_any_more()
    {
        var source = Voyage
            .Replace("protected override async IAsyncEnumerable<Problem> Rules()", "private IEnumerable<Problem> Validate()", StringComparison.Ordinal)
            .Replace("protected override async IAsyncEnumerable<Problem> DeletionRules()", "private async IAsyncEnumerable<Problem> ValidateDelete()", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source);

        Assert.Equal(["Validate", "ValidateDelete"], diagnostics.Where(static d => d.Id == "RASK203").Select(static d => d.Flagged()).Order(StringComparer.Ordinal));
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }
}
