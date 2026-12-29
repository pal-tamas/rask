using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// An entity's hooks (Saving, Creating, Updating(changed), Deleting) are async so they may ask the store, and one that asks
// nothing yields with no await and no warning; a rule method under a name nobody asks — Rules(), ChangeRules(),
// DeletionRules(), Validate(), ValidateDelete() — is RASK203.
public class RuleConventionAnalyzerTests
{
    // An override of what the base does not have, and so is handed no `changed`.
    private static readonly string[] NothingToOverride = ["CS0115", "CS0103"];

    private const string Voyage = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;

        public sealed class Voyage : Aggregate<System.Guid>
        {
            private readonly List<Leg> _legs = [];

            public bool Sealed { get; private set; }

            public int Berth { get; private set; }

            public IReadOnlyCollection<Leg> Legs => _legs;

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

        public sealed class Leg : Entity<System.Guid>
        {
            public int Days { get; private set; }

            protected override async IAsyncEnumerable<Problem> Saving()
            {
                if (Days < 0) yield return Problem.At(Days, "No days below zero.");
            }

            protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
            {
                if (changed.AnyExcept(() => Days)) yield return Problem.Whole("Only its days change.");
            }

            protected override async IAsyncEnumerable<Problem> Deleting()
            {
                if (Days > 0) yield return Problem.Whole("Spent.");
            }
        }

        public sealed record Mooring(int Number)
        {
            private IEnumerable<Problem> Rules()
            {
                if (Number < 0) yield return Problem.At(Number, "No berth below zero.");
            }
        }
        """;

    [Fact]
    public async Task Every_hook_override_compiles_with_no_warning_and_is_no_RASK203()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Voyage);

        var warnings = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity >= DiagnosticSeverity.Warning);
        var rask203 = await ModelStateAnalyzerHarness.RunAsync(new RuleConventionAnalyzer(), Voyage);

        Assert.Empty(warnings);
        Assert.Empty(rask203);
    }

    [Fact]
    public async Task A_Validate_and_a_ValidateDelete_are_RASK203_named_after_the_hook_they_become()
    {
        var source = """
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;
            namespace Fleet;

            public sealed class Ferry : Aggregate<System.Guid>
            {
                public bool Sealed { get; private set; }

                private IEnumerable<Problem> Validate()
                {
                    if (Sealed) yield return Problem.Whole("Sealed.");
                }

                private async IAsyncEnumerable<Problem> ValidateDelete()
                {
                    if (Sealed) yield return Problem.Whole("Sealed.");
                }

                public new void Delete() => base.Delete();
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RuleConventionAnalyzer(), source);

        Assert.Equal(["Validate", "ValidateDelete"], diagnostics.Select(static d => d.Flagged()));
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Saving()'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Deleting()'", diagnostics[1].GetMessage(), StringComparison.Ordinal);
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Theory]
    [InlineData("Saving()", "Rules()", "Saving()")]
    [InlineData("Updating(Changes changed)", "ChangeRules()", "Updating(Changes changed)")]
    [InlineData("Deleting()", "DeletionRules()", "Deleting()")]
    public async Task An_override_by_another_name_of_an_aggregate_and_of_a_child_is_RASK203_named_after_its_hook(string hook, string old, string becomes)
    {
        var source = Voyage.Replace("IAsyncEnumerable<Problem> " + hook, "IAsyncEnumerable<Problem> " + old, StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RuleConventionAnalyzer(), source, unbound: NothingToOverride);

        Assert.Equal([old[..^2], old[..^2]], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, d => Assert.Contains("'protected override async IAsyncEnumerable<Problem> " + becomes + "'", d.GetMessage(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_value_objects_Rules_a_child_ValidateDelete_and_a_plain_class_are_no_RASK203()
    {
        var source = Voyage + """

            public sealed class Ledger
            {
                private IEnumerable<Problem> Rules() { yield break; }

                private IEnumerable<Problem> DeletionRules() { yield break; }
            }

            public sealed class Stop : Entity<System.Guid>
            {
                private IEnumerable<Problem> ValidateDelete() { yield break; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RuleConventionAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
