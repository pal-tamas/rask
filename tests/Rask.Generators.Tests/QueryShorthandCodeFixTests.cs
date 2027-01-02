using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK299, RASK300 and RASK301 quick-fixes write the read in the read face's own words — and Fix all writes every
///     one in the file.
/// </summary>
public class QueryShorthandCodeFixTests
{
    private static readonly string[] Assemblies = ["Rask.Data", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK299_fix_all_reads_each_row_by_its_id_off_the_read_face()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static async Task<object?> One(ProviderId id) => await Provider.Where(p => p.Id == id).First();
                public static async Task<object?> Maybe(ProviderId id) => (await Provider.Where(p => p.Id == id)).SingleOrDefault()?.Name;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ReadByIdAnalyzer(), new QueryShorthandCodeFixProvider(), "RASK299", source, Assemblies);

        Assert.Contains("One(ProviderId id) => await Provider.Single(id);", fixed_, StringComparison.Ordinal);
        Assert.Contains("Maybe(ProviderId id) => (await Provider.SingleOrDefault(id))?.Name;", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK300_fix_compares_the_navigation()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static ModelQuery<TransactionRead> Load(ProviderId id) => Transaction.Where(t => t.ProviderId == id);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ReadReferenceIdAnalyzer(), new QueryShorthandCodeFixProvider(), "RASK300", source, Assemblies);

        Assert.Contains("Transaction.Where(t => t.Provider == id);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK308_fix_compares_with_null()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static ModelQuery<TransactionRead> Load() => Transaction.Where(t => t.Provider != default);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ReadReferenceIdAnalyzer(), new QueryShorthandCodeFixProvider(), "RASK308", source, Assemblies);

        Assert.Contains("Transaction.Where(t => t.Provider != null);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK301_fix_all_drops_each_Value_a_query_needs_no_more()
    {
        var source = ReadShorthandSources.Fleet + """
            public static class Reads
            {
                public static ModelQuery<ProviderRead> Load(string typed) =>
                    Provider.Where(p => p.Name.Value.StartsWith(typed)).OrderBy(p => p.Name.Value);
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ValueInQueryAnalyzer(), new QueryShorthandCodeFixProvider(), "RASK301", source, Assemblies);

        Assert.Contains("Provider.Where(p => p.Name.StartsWith(typed)).OrderBy(p => p.Name);", fixed_, StringComparison.Ordinal);
    }
}
