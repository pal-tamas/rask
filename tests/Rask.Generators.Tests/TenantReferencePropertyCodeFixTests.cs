using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK238 quick-fix: an aggregate naming a row of a tenant's declares its own tenant first in its body —
///     <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>.
/// </summary>
public class TenantReferencePropertyCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK238_fix_writes_the_get_only_Tenant_reference_of_the_referenced_rows_tenant_first_in_the_body()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Fleet;
            public sealed record SupplyId(Guid Value);
            public sealed class Partner : TenantAggregate<Guid> { }
            public sealed class Supply : Aggregate<SupplyId>
            {
                public BelongsTo<Partner> Tenant { get; }
            }
            public sealed class Distribution : Aggregate<Guid>
            {
                public BelongsTo<Supply> Supply { get; private set; }
            }
            """;

        var fixed_ = (await CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantReferenceAnalyzer(), new TenantReferenceCodeFixProvider(), "RASK238", source, Assemblies)).Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Contains(
            "public sealed class Distribution : Aggregate<Guid>\n{\n    public BelongsTo<Partner> Tenant { get; }\n\n    public BelongsTo<Supply> Supply { get; private set; }",
            fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IBelongsTo", fixed_, StringComparison.Ordinal);
    }
}
