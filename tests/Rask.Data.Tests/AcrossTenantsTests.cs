using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary><c>AcrossTenants("why")</c>: a declaration the RASK149 analyzer reads, which changes nothing in the model.</summary>
public sealed class AcrossTenantsTests
{
    private sealed class Badge
    {
        public Guid Id { get; set; }

        public string Code { get; set; } = "";

        public DateTime From { get; set; }

        public DateTime? To { get; set; }
    }

    [Fact]
    public void AcrossTenants_leaves_the_index_and_the_key_exactly_as_they_were()
    {
        var builder = new ModelBuilder();
        var badge = builder.Entity<Badge>();

        var index = badge.HasIndex(b => b.Code).IsUnique("Taken.").AcrossTenants("a badge is printed once, for every partner");
        var key = badge.HasAlternateKey(b => b.Code).AcrossTenants("one code everywhere");
        var rule = badge.NoOverlap(b => b.Code, b => b.From, b => b.To, "Held.").AcrossTenants("one card, one holder");

        Assert.True(index.Metadata.IsUnique);
        Assert.Equal(["Code"], index.Metadata.Properties.Select(static p => p.Name));
        Assert.Equal(["Code"], key.Metadata.Properties.Select(static p => p.Name));
        Assert.NotNull(rule);
        Assert.DoesNotContain(index.Metadata.GetAnnotations(), static a => a.Name.Contains("Tenant", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AcrossTenants_without_a_reason_is_refused(string reason)
    {
        var index = new ModelBuilder().Entity<Badge>().HasIndex(b => b.Code);

        var refused = Record.Exception(() => index.AcrossTenants(reason));

        Assert.IsType<ArgumentException>(refused);
    }
}
