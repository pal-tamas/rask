using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK351: an aggregate moved off a retired write marker onto the openers — IUpdatable taken off for
///     <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c>, IDeletable taken off for
///     <c>public new void Delete() =&gt; base.Delete();</c>, ISoftDeletes taken off for the archive that replaced soft delete
///     (<c>ArchivedAt</c> with its <c>Archive()</c> / <c>Restore()</c> openers), and an aggregate with
///     no factory given <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>, made partial.
/// </summary>
public class RetiredMarkerCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    private static Task<string> FixAll(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    [Fact]
    public async Task IDeletable_becomes_the_public_Delete_and_an_aggregate_with_no_factory_gets_the_Create_opener()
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

        var fixed_ = Normal(await Fix(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            using System.Threading.Tasks;
            namespace Shop;
            public sealed partial class Supply : Aggregate<Guid>, IVersioned
            {
                public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);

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
            public sealed class Supply : Aggregate<Guid>, IUpdatable, IVersioned
            {
                public string Note { get; private set; } = "";
                public void Update(string note) => Note = note;
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed partial class Supply : Aggregate<Guid>, IVersioned\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Delete", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("base.Update", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Delete_the_aggregate_writes_already_is_kept_and_given_its_new()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                public bool Locked { get; private set; }
                public void Delete()
                {
                    if (Locked) throw new InvalidOperationException();
                    base.Delete();
                }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed partial class Supply : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("    public new void Delete()\n    {\n        if (Locked)", fixed_, StringComparison.Ordinal);
        Assert.Single(fixed_.Split("void Delete()").Skip(1));
    }

    [Theory]
    [InlineData("public sealed class Tag : Aggregate<int>, IDeletable { }")]
    [InlineData("public sealed class Tag : Aggregate<int>, IDeletable;")]
    public async Task An_empty_or_bodiless_class_gets_a_body_holding_the_Create_opener_and_the_Delete(string declaration)
    {
        var source = "using Rask.Data;\nnamespace Shop;\n" + declaration + "\n";

        var fixed_ = Normal(await Fix(source));

        Assert.Contains(
            "public sealed partial class Tag : Aggregate<int>\n{\n    public static Task<Tag> Create(CreateRequest r) => Create<Tag>(r);\n\n    public new void Delete() => base.Delete();\n}",
            fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ISoftDeletes_on_a_root_becomes_the_archive_with_public_openers()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, ISoftDeletes
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            using System.Threading.Tasks;
            namespace Shop;
            public sealed partial class Order : Aggregate<Guid>
            {
                public static Task<Order> Create(CreateRequest r) => Create<Order>(r);

                public string Note { get; private set; } = "";

                public Moment? ArchivedAt { get; }

                public new void Archive() => base.Archive();

                public new void Restore() => base.Restore();
            }
            """, fixed_);
    }

    [Fact]
    public async Task ISoftDeletes_on_a_child_becomes_the_archive_its_parent_opens_internally()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Line : Entity<Guid>, IHasTimestamps, ISoftDeletes
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Line : Entity<Guid>, IHasTimestamps
            {
                public string Note { get; private set; } = "";

                public Moment? ArchivedAt { get; }

                internal new void Archive() => base.Archive();

                internal new void Restore() => base.Restore();
            }
            """, fixed_);
    }

    [Fact]
    public async Task ISoftDeletes_keeps_what_the_class_declares_of_the_archive_and_writes_only_the_rest()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, ISoftDeletes
            {
                public static Order Opened() => new();
                private Moment? ArchivedAt { get; }
                public new void Archive() => base.Archive();
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public static Order Opened() => new();
                private Moment? ArchivedAt { get; }
                public new void Archive() => base.Archive();

                public new void Restore() => base.Restore();
            }
            """, fixed_);
    }

    [Fact]
    public async Task ISoftDeletes_on_a_bodiless_class_gets_the_whole_body()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tag : Aggregate<int>, ISoftDeletes;
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains(
            "public sealed partial class Tag : Aggregate<int>\n{\n    public static Task<Tag> Create(CreateRequest r) => Create<Tag>(r);\n\n"
            + "    public Moment? ArchivedAt { get; }\n\n    public new void Archive() => base.Archive();\n\n"
            + "    public new void Restore() => base.Restore();\n}",
            fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_moves_every_aggregate_and_both_markers_of_one()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable
            {
                public string Note { get; private set; } = "";
                public void Update(string note) => Note = note;
            }
            public sealed class Tag : Aggregate<int>, IDeletable
            {
                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Contains("public sealed partial class Supply : Aggregate<Guid>, IVersioned\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class Tag : Aggregate<int>\n", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("public new void Delete() => base.Delete();").Length - 1);
        Assert.Contains("public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public static Task<Tag> Create(CreateRequest r) => Create<Tag>(r);", fixed_, StringComparison.Ordinal);
        Assert.Single(fixed_.Split("using System.Threading.Tasks;").Skip(1));
        Assert.DoesNotContain("IUpdatable", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IDeletable", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IUpdatable_without_an_Update_of_its_own_gets_the_Update_opener_and_the_class_is_made_partial()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IUpdatable, IVersioned
            {
                public string Note { get; private set; } = "";
                private static Supply Built(string note) => new() { Note = note };
                public static Task<Supply> Create(string note) => Create<Supply>(() => Built(note));
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed partial class Supply : Aggregate<Guid>, IVersioned\n{\n    public void Update(UpdateRequest r) => base.Update(r);\n\n    public string Note", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateRequest", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_aggregate_that_declares_a_factory_gets_no_Create_opener_and_stays_as_it_is_declared()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                public string Note { get; private set; } = "";
                private static Supply Create(string note) => new() { Note = note };
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Supply : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateRequest", fixed_, StringComparison.Ordinal);
        Assert.Contains("    public new void Delete() => base.Delete();\n}", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_over_both_markers_of_an_aggregate_with_no_factory_writes_each_opener_once()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IUpdatable, IDeletable
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            using System.Threading.Tasks;
            namespace Shop;
            public sealed partial class Supply : Aggregate<Guid>
            {
                public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);

                public void Update(UpdateRequest r) => base.Update(r);

                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """, fixed_);
    }

    [Fact]
    public async Task What_the_fix_writes_is_no_RASK351_again()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>, ISoftDeletes, IDeletable
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = await FixAll(source);

        var again = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), fixed_, "Rask.Data");
        Assert.DoesNotContain(again, static d => d.Id == "RASK351");
        Assert.Single(Normal(fixed_).Split("public new void Delete() => base.Delete();").Skip(1));
        Assert.Single(Normal(fixed_).Split("public Moment? ArchivedAt { get; }").Skip(1));
        Assert.Single(Normal(fixed_).Split("public new void Restore() => base.Restore();").Skip(1));
    }

    [Fact]
    public async Task One_fix_all_moves_a_retired_marker_and_a_private_factory_of_one_class_together()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                private Supply() { }
                public string Note { get; private set; } = "";
                private static Supply Create(string note) => new() { Note = note };
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzersFixAllAsync(
            [new RetiredMarkerAnalyzer(), new CrudNamesAnalyzer()], new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data"));

        Assert.Contains("public sealed class Supply : Aggregate<Guid>\n", fixed_, StringComparison.Ordinal);
        Assert.Contains("public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
        Assert.Contains("public new void Delete() => base.Delete();", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("private static Supply", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Create(CreateRequest r)", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_opener_it_writes_brings_its_Task_using_into_a_file_without_one()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                private Supply() { }
                public string Note { get; private set; } = "";
                private static Supply Create(string note) => new() { Note = note };
            }
            """;

        var fixed_ = Normal(await CodeFixHarness.ApplyAnalyzersFixAllAsync(
            [new RetiredMarkerAnalyzer(), new CrudNamesAnalyzer()], new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data"));

        Assert.StartsWith("using System;\nusing Rask.Data;\nusing System.Threading.Tasks;\nnamespace Shop;\n", fixed_, StringComparison.Ordinal);
        Assert.Single(fixed_.Split("using System.Threading.Tasks;").Skip(1));
        Assert.Contains("public static Task<Supply> Create(string note) => Create<Supply>(() => new Supply() { Note = note });", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Task_a_global_using_brings_in_already_is_given_no_using_of_its_own()
    {
        const string source = """
            global using System.Threading.Tasks;
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, IDeletable
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Single(fixed_.Split("using System.Threading.Tasks;").Skip(1));
        Assert.Contains("public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class Session : Aggregate<Guid>, ISoftDeletes, IInfrastructure { }")]
    [InlineData("public sealed class Order : Aggregate<Guid>, ISoftDeletes { public new void Delete() => base.Delete(); }")]
    [InlineData("public sealed class Line : Entity<Guid>, ISoftDeletes { }")]
    public async Task ISoftDeletes_is_retired_wherever_it_is_said(string declaration)
    {
        var source = "using System;\nusing Rask.Data;\nnamespace Shop;\n" + declaration + "\n";

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), source, "Rask.Data");

        var diagnostic = Assert.Single(diagnostics, static d => d.Id == "RASK351");
        Assert.Contains("archiving replaces soft delete", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public sealed class Order : Aggregate<Guid>, IVersioned { }")]
    [InlineData("public interface ISoftDeletes { } public sealed class Order : Entity<Guid>, ISoftDeletes { }")]
    public async Task What_is_no_retired_marker_is_told_nothing(string declaration)
    {
        var source = "using System;\nusing Rask.Data;\nnamespace Shop;\n" + declaration + "\n";

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), source, "Rask.Data");

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK351");
    }
}
