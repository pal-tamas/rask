using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK394: a filter that lets every row through without a value is handed one that may be missing.</summary>
public sealed class GivenFilterAnalyzerTests
{
    [Theory]
    [InlineData("name", "ProviderName name", "p.Name")]
    [InlineData("id", "ProviderId id", "p.Id", "CS0019", "CS0411", "CS1503")] // a value type that is there does not compile either
    public async Task A_value_that_is_always_there_is_refused(string value, string parameter, string member, params string[] unbound)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new GivenFilterAnalyzer(), Source(parameter, $"Rows.Where({value}, (p, v) => {member} == v)"), unbound: unbound);

        var diagnostic = Assert.Single(diagnostics, d => d.Id == "RASK394");
        Assert.Equal((DiagnosticSeverity.Error, value), (diagnostic.Severity, diagnostic.Flagged()));
        Assert.Contains(".Where(p => …)", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ProviderName? value", "Rows.Where(value, (p, v) => p.Name == v)")]
    [InlineData("ProviderId? value", "Rows.Where(value, (p, v) => p.Id == v)")]
    [InlineData("string value", "Rows.Where(value, (p, v) => p.Name.Value.Contains(v))")] // it may be blank
    [InlineData("System.Collections.Generic.List<ProviderId> value", "Rows.Where(value, (p, v) => v.Contains(p.Id))")] // and this empty
    [InlineData("ProviderName value", "Rows.Where(p => p.Name == value)")]
    public async Task A_value_that_may_be_missing_and_a_plain_filter_are_not(string parameter, string read)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new GivenFilterAnalyzer(), Source(parameter, read));

        Assert.Empty(diagnostics);
    }

    private static string Source(string parameter, string read) =>
        ReadShorthandSources.Fleet + $$"""
            public static class Reads
            {
                private static ModelQuery<ProviderRead> Rows => GeneratedReadQuery.Of<ProviderRead>();

                public static ModelQuery<ProviderRead> Load({{parameter}}) => {{read}};
            }
            """;
}
