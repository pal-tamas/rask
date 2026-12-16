using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK238 quick-fix: an aggregate naming a tenant's aggregate declares <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>.</summary>
public class TenantReferenceCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK238_fix_declares_the_Tenant_of_the_referenced_aggregates_tenant_as_its_first_member()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed record SupplyId(Guid Value);
            public sealed class Partner : TenantAggregate<Guid> { }
            public sealed class Supply : Aggregate<SupplyId> { public BelongsTo<Partner> Tenant { get; } }
            public sealed class Distribution : Aggregate<Guid>
            {
                public BelongsTo<Supply> Supply { get; private set; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantReferenceAnalyzer(), new TenantReferenceCodeFixProvider(), "RASK238", source, Assemblies);

        var text = fixed_.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("public sealed class Distribution : Aggregate<Guid>\n{\n    public BelongsTo<Partner> Tenant { get; }", text, StringComparison.Ordinal);
    }
}
