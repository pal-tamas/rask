using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK375 quick-fix: an aggregate that keeps a tenant key says <c>IBelongsTo&lt;Tenant&gt;</c>.</summary>
public class TenantKeyCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK375_fix_adds_IBelongsTo_of_the_apps_one_tenant()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed class Partner : Aggregate<Guid>, ITenant { }
            public sealed class Ledger : Aggregate<Guid>, IVersioned
            {
                public Guid? TenantId { get; private set; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantKeyAnalyzer(), new TenantReferenceCodeFixProvider(), "RASK375", source, Assemblies);

        Assert.Contains("public sealed class Ledger : Aggregate<Guid>, IVersioned, IBelongsTo<Partner>", fixed_, StringComparison.Ordinal);
    }
}
