using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// RASK168: a LINQ query that compares a <c>Secret</c> — stored as a ciphertext made anew on every write, so no row would
/// ever match — while the same comparison in memory, or one over another column, is left alone.
/// </summary>
public class SecretQueryAnalyzerTests
{
    private const string Queried = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Linq.Expressions;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;

        public sealed partial record ApiKey(string Value) : Secret;
        public sealed partial record PartnerName(string Value) : Text(Value, MaxLength: 100);
        public sealed class Partner : Aggregate<Guid>
        {
            private Partner() { }
            public PartnerName Name { get; private set; } = null!;
            public ApiKey? Key { get; private set; }
        }

        """;

    [Fact]
    public async Task Each_comparison_of_a_secret_inside_a_query_is_a_RASK168_error()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SecretQueryAnalyzer(), Queried + """
            public static class Lookups
            {
                public static IQueryable<Partner> ByKey(IQueryable<Partner> rows, ApiKey key) => rows.Where(p => p.Key == key);
                public static IQueryable<Partner> Other(IQueryable<Partner> rows, ApiKey key) => rows.Where(p => key != p.Key);
                public static IQueryable<Partner> ByEquals(IQueryable<Partner> rows, ApiKey key) => rows.Where(p => p.Key!.Equals(key));
                public static IQueryable<Partner> Among(IQueryable<Partner> rows, List<ApiKey> keys) => rows.Where(p => keys.Contains(p.Key!));
                public static Expression<Func<Partner, bool>> Kept(ApiKey key) => p => p.Key == key;
            }
            """);

        Assert.Equal(
            ["p.Key == key", "key != p.Key", "p.Key!.Equals(key)", "keys.Contains(p.Key!)", "p.Key == key"],
            diagnostics.Select(static d => d.Flagged()));
        Assert.All(diagnostics, static d => Assert.Equal(("RASK168", DiagnosticSeverity.Error), (d.Id, d.Severity)));
        Assert.Contains("'ApiKey'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_secret_compared_in_memory_a_null_check_and_a_query_over_another_column_are_not_RASK168()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new SecretQueryAnalyzer(), Queried + """
            public static class Lookups
            {
                public static IEnumerable<Partner> InMemory(IEnumerable<Partner> rows, ApiKey key) => rows.Where(p => p.Key == key);
                public static bool Same(Partner partner, ApiKey key) => partner.Key == key;
                public static Func<Partner, bool> Compiled(ApiKey key) => p => p.Key == key;
                public static IQueryable<Partner> ByName(IQueryable<Partner> rows, PartnerName name) => rows.Where(p => p.Name == name);
                public static IQueryable<Partner> Keyed(IQueryable<Partner> rows) => rows.Where(p => p.Key != null);
            }
            """);

        Assert.Empty(diagnostics);
    }
}
