using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK203: a Validate() or ValidateDelete() no save asks, made the override of Rask's base that it does.</summary>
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
        {{members}}

            public new void Delete() => base.Delete();
        }
        """;

    [Fact]
    public async Task A_sync_Validate_becomes_the_async_Rules_override_with_its_body_kept()
    {
        var source = Source("""
                private IEnumerable<Problem> Validate()
                {
                    if (Litres < 0) yield return Problem.At(Litres, "Not below zero.");
                }
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredRuleConventionAnalyzer(), new RuleOverrideCodeFixProvider(), "RASK203", source, "Rask.Data", "Rask.Core");

        Assert.Contains("protected override async IAsyncEnumerable<Problem> Rules()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Litres < 0) yield return Problem.At(Litres, \"Not below zero.\");", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Validate", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_async_ValidateDelete_becomes_the_DeletionRules_override()
    {
        var source = Source("""
                private async IAsyncEnumerable<Problem> ValidateDelete()
                {
                    await Task.Yield();
                    if (Litres > 0) yield return Problem.Whole("Empty it first.");
                }
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredRuleConventionAnalyzer(), new RuleOverrideCodeFixProvider(), "RASK203", source, "Rask.Data", "Rask.Core");

        Assert.Contains("protected override async IAsyncEnumerable<Problem> DeletionRules()", fixed_, StringComparison.Ordinal);
        Assert.Contains("if (Litres > 0) yield return Problem.Whole(\"Empty it first.\");", fixed_, StringComparison.Ordinal);
    }
}
