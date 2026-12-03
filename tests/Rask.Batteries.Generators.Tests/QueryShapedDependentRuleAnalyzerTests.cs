using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK223: a dependent whose delete rule the parent's delete must ask of each row, where Problem.When would count them.</summary>
public class QueryShapedDependentRuleAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string rules, bool held = true) =>
        ModelStateAnalyzerHarness.RunAsync(new QueryShapedDependentRuleAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            using Rask.Values;
            namespace Ledger;
            public sealed class TransactionFile : Aggregate<Guid>, IDeletable
            {
                {{(held ? "public HasMany<Transaction> Transactions { get; } = [];" : "")}}
            }

            public sealed class Transaction : Aggregate<Guid>, IDeletable
            {
                public BelongsTo<TransactionFile>? File { get; private set; }
                public bool Filed { get; private set; }

                {{rules}}
            }
            """);

    [Fact]
    public async Task A_dependents_imperative_rule_is_RASK223()
    {
        var diagnostics = await Run("""
            protected override async IAsyncEnumerable<Problem> DeletionRules()
            {
                if (Filed) yield return Problem.Whole("Filed.");
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK223", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.StartsWith(
            "'Transaction' is a dependent of TransactionFile.Transactions, and its DeletionRules() is asked of each Transaction",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dependents_query_shaped_rule_is_not_RASK223()
    {
        var diagnostics = await Run("""
            protected override async IAsyncEnumerable<Problem> DeletionRules()
            {
                yield return Problem.When(() => Filed, "Filed.");
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_imperative_rule_of_an_aggregate_no_parent_holds_is_not_RASK223()
    {
        var diagnostics = await Run(
            """
            protected override async IAsyncEnumerable<Problem> DeletionRules()
            {
                if (Filed) yield return Problem.Whole("Filed.");
            }
            """,
            held: false);

        Assert.Empty(diagnostics);
    }
}
