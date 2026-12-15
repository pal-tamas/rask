using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK365: a retired storage marker taken off — the stamps a timestamp marker asked for declared get-only in its place —
///     and a stamp's setter taken off.
/// </summary>
public class RetiredStorageMarkerCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static async Task<string> Fix(string source) =>
        Normal(await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredStorageMarkerAnalyzer(), new RetiredStorageMarkerCodeFixProvider(), "RASK365", source, "Rask.Data"));

    private static async Task<string> FixAll(string source) =>
        Normal(await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RetiredStorageMarkerAnalyzer(), new RetiredStorageMarkerCodeFixProvider(), "RASK365", source, "Rask.Data"));

    [Fact]
    public async Task IVersioned_is_taken_off_with_its_comma()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned, IDeletable
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IDeletable\n", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IHasTimestamps_becomes_the_two_stamps_declared_get_only()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IHasTimestamps
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Equal("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Timestamp CreatedAt { get; }
                public Timestamp UpdatedAt { get; }

                public string Note { get; private set; } = "";
            }
            """, fixed_);
    }

    [Fact]
    public async Task A_stamp_the_class_already_declares_is_not_declared_again_and_one_without_the_using_is_named_in_full()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IHasTimestamps
            {
                public Rask.Values.Timestamp CreatedAt { get; }
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Rask.Values.Timestamp UpdatedAt { get; }

                public Rask.Values.Timestamp CreatedAt { get; }
            }
            """, fixed_);
    }

    [Fact]
    public async Task Fix_all_takes_every_marker_off_a_class_and_declares_each_stamp_once()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IHasCreatedAt, IVersioned, IHasUpdatedAt, IDeletable
            {
                public string Note { get; private set; } = "";
            }

            public sealed class Line : Entity<Guid>, IHasCreatedAt
            {
            }
            """;

        var fixed_ = await FixAll(source);

        Assert.Equal("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                public Timestamp CreatedAt { get; }
                public Timestamp UpdatedAt { get; }

                public string Note { get; private set; } = "";
            }

            public sealed class Line : Entity<Guid>
            {
                public Timestamp CreatedAt { get; }
            }
            """, fixed_);
    }

    [Fact]
    public async Task IInfrastructure_on_an_app_s_table_is_taken_off_with_the_colon_when_it_is_the_only_one()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Note : IInfrastructure
            {
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed class Note\n{", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stamp_with_a_setter_is_declared_get_only()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Timestamp CreatedAt { get; private set; }
                public Timestamp UpdatedAt { get; }
            }
            """;

        var fixed_ = await Fix(source);

        Assert.Contains("public Timestamp CreatedAt { get; }\n", fixed_, StringComparison.Ordinal);
    }
}
