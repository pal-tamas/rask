using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// An entity's hooks (Saving, Creating, Updating(changed), Deleting) are async so they may ask the store, and one that asks
// nothing yields with no await and no warning; a rule method under a retired name — Rules(), ChangeRules(),
// DeletionRules(), Validate(), ValidateDelete() — is RASK203, and a retired IsNew / IsChanged(…) is RASK230.
public class RetiredRuleConventionAnalyzerTests
{
    // A method that overrides what the base no longer has, and a name that binds to nothing: what the retired code meets.
    private static readonly string[] Retired = ["CS0115", "CS0103"];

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
    public async Task Every_hook_override_compiles_with_no_warning_and_is_no_RASK203_or_RASK230()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Voyage);

        var warnings = compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity >= DiagnosticSeverity.Warning);
        var rask203 = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), Voyage);
        var rask230 = await ModelStateAnalyzerHarness.RunAsync(new RetiredChangeQuestionAnalyzer(), Voyage);

        Assert.Empty(warnings);
        Assert.Empty(rask203);
        Assert.Empty(rask230);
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

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source);

        Assert.Equal(["Validate", "ValidateDelete"], diagnostics.Select(static d => d.Flagged()));
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Saving()'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'protected override async IAsyncEnumerable<Problem> Deleting()'", diagnostics[1].GetMessage(), StringComparison.Ordinal);
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Theory]
    [InlineData("Saving()", "Rules()", "Saving()")]
    [InlineData("Updating(Changes changed)", "ChangeRules()", "Updating(Changes changed)")]
    [InlineData("Deleting()", "DeletionRules()", "Deleting()")]
    public async Task An_old_override_of_an_aggregate_and_of_a_child_is_RASK203_named_after_its_hook(string hook, string old, string becomes)
    {
        var source = Voyage.Replace("IAsyncEnumerable<Problem> " + hook, "IAsyncEnumerable<Problem> " + old, StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source, unbound: Retired);

        Assert.Equal([old[..^2], old[..^2]], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, d => Assert.Contains("'protected override async IAsyncEnumerable<Problem> " + becomes + "'", d.GetMessage(), StringComparison.Ordinal));
        Assert.Equal(becomes[..becomes.IndexOf('(', StringComparison.Ordinal)], diagnostics[0].Properties["Hook"]);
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

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredRuleConventionAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_IsNew_or_an_IsChanged_left_in_an_aggregate_or_a_child_is_RASK230_pointing_at_the_hooks()
    {
        var source = Voyage
            .Replace("if (Berth < 0)", "if (IsNew && IsChanged(() => Berth))", StringComparison.Ordinal)
            .Replace("if (Days < 0)", "if (IsChanged(except: () => Days))", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredChangeQuestionAnalyzer(), source, unbound: Retired);

        Assert.Equal(["IsNew", "IsChanged", "IsChanged"], diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, static d => Assert.Contains("'Updating(Changes changed)'", d.GetMessage(), StringComparison.Ordinal));
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public async Task An_IsNew_of_the_entitys_own_or_of_another_object_is_no_RASK230()
    {
        var source = Voyage
            .Replace("public int Berth { get; private set; }", "public int Berth { get; private set; }\n\n    public bool IsNew { get; private set; }", StringComparison.Ordinal)
            .Replace("if (Berth < 0)", "if (IsNew && new Draft().IsChanged)", StringComparison.Ordinal)
            + """

            public sealed class Draft
            {
                public bool IsChanged { get; set; }

                public bool Ask() => IsChanged;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RetiredChangeQuestionAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
