using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK351: an aggregate moved off a retired write marker — IUpdatable taken off, IDeletable taken off for
///     <c>public new void Delete() =&gt; base.Delete();</c>, and an ISoftDeletes root given the same member.
/// </summary>
public class RetiredMarkerCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    private static Task<string> FixAll(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    [Fact]
    public async Task IDeletable_becomes_the_public_Delete_that_opts_the_aggregate_in()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned
            {
                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned
            {
                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """, fixed_);
    }

    [Fact]
    public async Task IUpdatable_beside_a_written_Update_is_only_taken_off()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned
            {
                public string Note { get; private set; } = "";
                public void Update(string note) => Note = note;
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IVersioned\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Delete", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Delete_the_aggregate_writes_already_is_kept_and_given_its_new()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public bool Locked { get; private set; }
                public new void Delete()
                {
                    if (Locked) throw new InvalidOperationException();
                    base.Delete();
                }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Supply : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("    public new void Delete()\n    {\n        if (Locked)", fixed_, StringComparison.Ordinal);
        Assert.Single(fixed_.Split("void Delete()").Skip(1));
    }

    [Theory]
    [InlineData("public sealed class Tag : Aggregate<int> {
        public new void Delete() => base.Delete();
    }")]
    [InlineData("public sealed class Tag : Aggregate<int>
    {
        public new void Delete() => base.Delete();
    }")]
    public async Task An_empty_or_bodiless_class_gets_a_body_holding_the_Delete(string declaration)
    {
        var source = "using Rask.Data;\nnamespace Shop;\n" + declaration + "\n";

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Tag : Aggregate<int>\n{\n    public new void Delete() => base.Delete();\n}", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_soft_deleting_root_keeps_its_trait_and_gets_the_Delete_it_no_longer_has()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, ISoftDeletes
            {
                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Order : Aggregate<Guid>, ISoftDeletes\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("    public new void Delete() => base.Delete();\n}", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_moves_every_aggregate_and_both_markers_of_one()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned
            {
                public string Note { get; private set; } = "";
                public void Update(string note) => Note = note;

                public new void Delete() => base.Delete();
            }
            public sealed class Tag : Aggregate<int>
            {
                public string Name { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IVersioned\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed class Tag : Aggregate<int>\n", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("public new void Delete() => base.Delete();").Length - 1);
        Assert.DoesNotContain("IUpdatable", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IDeletable", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_the_fix_writes_is_no_RASK351_again()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, ISoftDeletes
            {
                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """;

        var fixed_ = await FixAll(source);

        var again = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), fixed_, "Rask.Data");
        Assert.DoesNotContain(again, static d => d.Id == "RASK351");
        Assert.Single(Normal(fixed_).Split("public new void Delete() => base.Delete();").Skip(1));
    }

    [Theory]
    [InlineData("public sealed class Session : Aggregate<Guid>, ISoftDeletes, IInfrastructure { }")]
    [InlineData("public sealed class Order : Aggregate<Guid>, ISoftDeletes { public new void Delete() => base.Delete(); }")]
    [InlineData("public sealed class Line : Entity<Guid>, ISoftDeletes { }")]
    [InlineData("public sealed class Order : Aggregate<Guid>, IVersioned { }")]
    public async Task What_is_no_retired_marker_is_told_nothing(string declaration)
    {
        var source = "using System;\nusing Rask.Data;\nnamespace Shop;\n" + declaration + "\n";

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), source, "Rask.Data");

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK351");
    }
}
