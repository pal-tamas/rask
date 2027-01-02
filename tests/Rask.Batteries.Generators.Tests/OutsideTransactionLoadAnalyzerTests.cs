using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK185: an aggregate loaded before the Db.Transaction that changes it.</summary>
public class OutsideTransactionLoadAnalyzerTests
{
    private static string Source(string work) => $$"""
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        namespace Shop;
        public sealed class Yard : Aggregate<Guid>
        {
            private Yard() { }
            public int Level { get; private set; }
            public void Fill(int litres) => Level += litres;
        }
        public static class YardModelExtensions
        {
            extension(Yard)
            {
                public static Task<Yard?> Find(Guid id) => Task.FromResult<Yard?>(null);
            }
            extension(Yard yard)
            {
                public Task Save() => Task.CompletedTask;
            }
        }
        public static class Moves
        {
            public static async Task Run(Guid id, Yard given)
            {
                {{work}}
            }
        }
        """;

    [Theory]
    [InlineData("var yard = (await Yard.Find(id))!; await Db.Transaction(async () => { yard.Fill(5); await yard.Save(); });", true)]
    [InlineData("var yard = (await Yard.Find(id))!; await Db.Transaction(() => yard.Save());", false)]
    [InlineData("var yard = (await Yard.Find(id))!; var n = await Db.Transaction(async () => { await yard.Save(); return yard.Level; });", true)]
    [InlineData("var yard = (await Yard.Find(id))!; await Db.Transaction(async () => await yard.Save()); Console.WriteLine(yard.Level);", false)]
    [InlineData("var yard = (await Yard.Find(id))!; Console.WriteLine(yard.Level); await Db.Transaction(async () => await yard.Save());", false)]
    [InlineData("Yard yard = null!, other = null!; await Db.Transaction(async () => await yard.Save());", false)]
    public async Task An_aggregate_read_before_the_transaction_that_changes_it_is_RASK185(string work, bool movable)
    {
        var source = Source(work);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OutsideTransactionLoadAnalyzer(), source);

        var flagged = Assert.Single(diagnostics);
        Assert.Equal("yard", flagged.Flagged());
        Assert.StartsWith("'yard' is a 'Yard' read before Db.Transaction", flagged.GetMessage(), StringComparison.Ordinal);
        Assert.Equal(DiagnosticSeverity.Info, flagged.Severity);
        Assert.Equal(movable, flagged.Properties.ContainsKey(OutsideTransactionLoadAnalyzer.MovableProperty));
    }

    [Theory]
    [InlineData("await Db.Transaction(async () => { var yard = (await Yard.Find(id))!; yard.Fill(5); await yard.Save(); });")]
    [InlineData("Yard? yard = null; await Db.Transaction(async () => { yard = await Yard.Find(id); await yard!.Save(); });")]
    [InlineData("await Db.Transaction(async () => { given.Fill(1); await given.Save(); });")]
    [InlineData("var yard = (await Yard.Find(id))!; yard.Fill(5); await yard.Save();")]
    [InlineData("await Db.Transaction(async () => { var yard = (await Yard.Find(id))!; await Db.Transaction(async () => await yard.Save()); });")]
    public async Task An_aggregate_loaded_inside_the_block_or_handed_in_is_not_RASK185(string work)
    {
        var source = Source(work);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OutsideTransactionLoadAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_warned_about_an_aggregate_loaded_outside_its_transaction()
    {
        var strict = StrictConfig.Severity("RASK185");
        var source = Source("var yard = (await Yard.Find(id))!; await Db.Transaction(async () => await yard.Save());");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new OutsideTransactionLoadAnalyzer(), source, options => options.WithSpecificDiagnosticOptions([new("RASK185", strict)]));

        Assert.Equal(ReportDiagnostic.Warn, strict);
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(diagnostics).Severity);
    }
}
