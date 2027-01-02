using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK178: a transaction that writes two different aggregates without saying why.</summary>
public class ManyAggregatesTransactionAnalyzerTests
{
    // The shape the generated writes take: extension blocks over the aggregates, beside their own methods.
    private static string Transaction(string work) => $$"""
        using System;
        using System.Data;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop;
        public sealed partial class Yard : Aggregate<Guid>
        {
            private Yard() { }
            public void Fill(int litres) { }
            public static Task<Yard> Open(string name, int code) => Create<Yard>(() => new Yard());
            public static Task<int> Probe(Guid id) => Task.FromResult(0);
        }
        // What the operation generator writes into the aggregate: an entry beside an operation and a factory.
        public sealed partial class Yard
        {
            public static Task Fill(Guid id, int litres) => Task.CompletedTask;
            public static Task<Guid> Open(string name) => Task.FromResult(Guid.Empty);
        }
        public sealed class Stand : Aggregate<Guid>
        {
            private Stand() { }
        }
        public static class YardModelExtensions
        {
            extension(Yard)
            {
                public static Task<Yard?> Find(Guid id) => Task.FromResult<Yard?>(null);
                public static Task<int> Count() => Task.FromResult(0);
                public static Task Delete(Guid id) => Task.CompletedTask;
            }
            extension(Yard yard)
            {
                public Task Save() => Task.CompletedTask;
            }
        }
        public static class StandModelExtensions
        {
            extension(Stand)
            {
                public static Task<Stand?> Find(Guid id) => Task.FromResult<Stand?>(null);
                public static Task<int> Count() => Task.FromResult(0);
            }
            extension(Stand stand)
            {
                public Task Save() => Task.CompletedTask;
            }
        }
        public static class Moves
        {
            public static async Task Run(Guid id, Yard yard, Stand stand)
            {
                {{work}}
            }
        }
        """;

    [Theory]
    [InlineData("await Db.Transaction(async () => { await yard.Save(); await stand.Save(); });")]
    [InlineData("await Db.Transaction(async () => { await Yard.Fill(id, 5); await stand.Save(); });")]
    [InlineData("await Db.Transaction(async () => { await Yard.Open(\"a\"); await stand.Save(); });")]
    [InlineData("await Db.Transaction(async () => { await Yard.Delete(id); await Task.Run(async () => await stand.Save()); });")]
    [InlineData("var n = await Db.Transaction(async () => { await yard.Save(); await stand.Save(); return 1; }, IsolationLevel.Serializable);")]
    public async Task Two_different_aggregates_written_in_one_transaction_without_a_reason_are_RASK178(string work)
    {
        var source = Transaction(work);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ManyAggregatesTransactionAnalyzer(), source);

        var flagged = Assert.Single(diagnostics);
        Assert.StartsWith("Db.Transaction(", flagged.Flagged(), StringComparison.Ordinal);
        Assert.Contains("writes 'Yard' and 'Stand'", flagged.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Info, flagged.Severity);
    }

    [Theory]
    [InlineData("await Db.Transaction(async () => { await yard.Save(); await Yard.Fill(id, 5); await yard.Save(); });")]
    [InlineData("await Db.Transaction(async () => { await yard.Save(); await stand.Save(); }, manyAggregates: \"The filling and its stand are only valid together\");")]
    [InlineData("await Db.Transaction(async () => { await Yard.Count(); await Yard.Probe(id); await Stand.Find(id); await yard.Save(); });")]
    [InlineData("await yard.Save(); await stand.Save();")]
    public async Task One_aggregate_a_stated_reason_or_reads_only_are_not_RASK178(string work)
    {
        var source = Transaction(work);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ManyAggregatesTransactionAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_warned_about_a_transaction_of_two_aggregates()
    {
        var strict = StrictConfig.Severity("RASK178");
        var source = Transaction("await Db.Transaction(async () => { await yard.Save(); await stand.Save(); });");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ManyAggregatesTransactionAnalyzer(), source, options => options.WithSpecificDiagnosticOptions([new("RASK178", strict)]));

        Assert.Equal(ReportDiagnostic.Warn, strict);
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(diagnostics).Severity);
    }
}
