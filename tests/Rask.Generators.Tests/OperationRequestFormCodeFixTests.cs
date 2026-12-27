using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     <c>b.Operation(c =&gt; c.Update, …)</c> where the aggregate's own <c>Update(…)</c> and the base's <c>Update(object)</c> make
///     <c>c.Update</c> a group no lambda can name (CS8917, CS1662) becomes the request form, which names the one entry.
/// </summary>
public class OperationRequestFormCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static readonly string[] Unbound = ["CS8917", "CS1662"];

    private static string Source(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop;
        public sealed class GasRefundCase : Aggregate<Guid>
        {
            private GasRefundCase() { }
            public string Terms { get; private set; } = "";
            public void Update(string terms) => Terms = terms;
            public static void Configure(EntityTypeBuilder<GasRefundCase> builder)
            {
                {{configure}}
            }
        }
        """;

    [Fact]
    public async Task A_lambda_that_cannot_name_Update_becomes_its_request()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixForAnyAsync(
            new OperationRequestFormCodeFixProvider(), Unbound, Source("builder.Operation(c => c.Update, forUpdate: true);"), Assemblies);

        Assert.Contains("builder.Operation<GasRefundCase.UpdateRequest>(forUpdate: true);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reason_given_in_place_stays_in_place()
    {
        var fixed_ = await CodeFixHarness.ApplyCompilerFixForAnyAsync(
            new OperationRequestFormCodeFixProvider(), Unbound,
            Source("builder.Operation(c => c.Update, \"A refund files its invoices\", forUpdate: true);"), Assemblies);

        Assert.Contains("builder.Operation<GasRefundCase.UpdateRequest>(\"A refund files its invoices\", forUpdate: true);", fixed_, StringComparison.Ordinal);
    }
}
