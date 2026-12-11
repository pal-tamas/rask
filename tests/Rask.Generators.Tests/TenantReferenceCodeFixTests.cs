using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK238 quick-fix: an aggregate naming a tenant's aggregate says <c>IBelongsTo&lt;Tenant&gt;</c>.</summary>
public class TenantReferenceCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK238_fix_adds_IBelongsTo_of_the_referenced_aggregates_tenant()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed record SupplyId(Guid Value);
            public sealed class Partner : Aggregate<Guid>, ITenant { }
            public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Partner> { }
            public sealed class Distribution : Aggregate<Guid>, IVersioned
            {
                public BelongsTo<Supply> Supply { get; private set; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantReferenceAnalyzer(), new TenantReferenceCodeFixProvider(), "RASK238", source, Assemblies);

        Assert.Contains("public sealed class Distribution : Aggregate<Guid>, IVersioned, IBelongsTo<Partner>", fixed_, StringComparison.Ordinal);
    }
}
