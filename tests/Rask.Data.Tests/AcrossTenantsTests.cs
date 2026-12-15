using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary><c>NoOverlap(…).AcrossTenants("why")</c>: a declaration the RASK197 analyzer reads, which changes nothing in the model.</summary>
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
    public void AcrossTenants_leaves_the_rule_exactly_as_it_was()
    {
        var badge = new ModelBuilder().Entity<Badge>();
        var plain = badge.NoOverlap(b => b.Code, b => b.From, b => b.To, "Held.");

        var rule = plain.AcrossTenants("one card, one holder");

        Assert.Same(plain, rule);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AcrossTenants_without_a_reason_is_refused(string reason)
    {
        var rule = new ModelBuilder().Entity<Badge>().NoOverlap(b => b.Code, b => b.From, b => b.To, "Held.");

        var refused = Record.Exception(() => rule.AcrossTenants(reason));

        Assert.IsType<ArgumentException>(refused);
    }
}
