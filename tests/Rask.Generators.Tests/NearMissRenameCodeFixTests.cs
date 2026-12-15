using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK366: a near miss of a name Rask reads, renamed to it with every reference.</summary>
public class NearMissRenameCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public async Task A_near_miss_stamp_is_renamed_with_its_references()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Moment CreatedOn { get; }
                public bool IsNew => CreatedOn.Utc > DateTimeOffset.UtcNow.AddDays(-1);
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new NearMissNameAnalyzer(), new NearMissRenameCodeFixProvider(), "RASK366", source, "Rask.Data"));

        Assert.Contains("public Moment CreatedAt { get; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public bool IsNew => CreatedAt.Utc", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("CreatedOn", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletedAt_held_as_a_moment_is_renamed_to_ArchivedAt()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Moment? DeletedAt { get; }
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new NearMissNameAnalyzer(), new NearMissRenameCodeFixProvider(), "RASK366", source, "Rask.Data"));

        Assert.Contains("public Moment? ArchivedAt { get; }", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_rename_is_offered_for_a_near_miss_of_another_type()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public bool Archived { get; private set; }
            }
            """;

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new NearMissNameAnalyzer(), new NearMissRenameCodeFixProvider(), "RASK366", source, "Rask.Data");

        Assert.False(offered);
    }
}
