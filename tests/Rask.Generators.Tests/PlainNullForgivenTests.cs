using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK199 on a type that is not Rask's: nothing suppressed, and fixes that say what is true.</summary>
public class PlainNullForgivenTests
{
    private const string Plain = """
        using System.Collections.Generic;
        namespace Package;
        public sealed class Report
        {
            public string Title { get; set; } = null!;
            public string Owner { get; private set; } = null!;
            private string _cache = null!;
            public string Read() => _cache + Owner;
        }
        public sealed class ExportOptions
        {
            public string Folder { get; set; } = null!;
            public List<string> Columns { get; set; } = null!;
        }
        """;

    [Fact]
    public async Task A_plain_class_hears_RASK199_with_the_fixes_its_members_allow()
    {
        var found = await CodeFixHarness.AnalyzerDiagnosticsAsync(new NullForgivenInitializerAnalyzer(), Plain);

        var fixes = found.OrderBy(static d => d.Location.SourceSpan.Start)
            .Select(static d => d.GetMessage().Split('\'')[1] + ":" + d.Properties["Fix"])
            .ToList();
        Assert.Equal(["Title:Required,Nullable", "Owner:Nullable", "_cache:Nullable", "Folder:EmptyText,Nullable", "Columns:EmptyCollection,Nullable"], fixes);
    }

    [Theory]
    [InlineData("RASK199_Required", "public required string Title { get; set; }")]
    [InlineData("RASK199_Nullable", "public string? Title { get; set; }")]
    public async Task The_RASK199_fixes_make_a_plain_property_required_or_nullable(string fix, string expected)
    {
        var source = """
            namespace Package;
            public sealed class Report
            {
                public string Title { get; set; } = null!;
                public int Pages { get; set; }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyNamedAnalyzerFixAsync(
            new NullForgivenInitializerAnalyzer(), new NullForgivenInitializerCodeFixProvider(), "RASK199", source, fix);

        Assert.Contains(expected + "\n", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK199_fix_gives_an_options_text_an_empty_default()
    {
        var source = """
            namespace Package;
            public sealed class ExportOptions
            {
                public string Folder { get; set; } = null!;
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyNamedAnalyzerFixAsync(
            new NullForgivenInitializerAnalyzer(), new NullForgivenInitializerCodeFixProvider(), "RASK199", source, "RASK199_EmptyText");

        Assert.Contains("public string Folder { get; set; } = \"\";", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_plain_holder_of_data_becomes_a_positional_record_with_its_callers()
    {
        var source = """
            namespace Package;
            public sealed class ExportRow
            {
                public string Plate { get; set; } = null!;
                public string Company { get; init; } = null!;
            }
            public static class Export
            {
                public static ExportRow One(string p, string c) => new ExportRow { Plate = p, Company = c };
                public static ExportRow Two(string p, string c) => new() { Company = c, Plate = p };
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyNamedAnalyzerFixAsync(
            new NullForgivenInitializerAnalyzer(), new RecordFromClassCodeFixProvider(), "RASK199", source, "RASK199_Record");

        Assert.Contains("public sealed record ExportRow(string Plate, string Company);", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> new ExportRow(p, c);", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> new(Company: c, Plate: p);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_holder_whose_member_is_written_after_it_is_made_is_not_offered_the_record()
    {
        var source = """
            namespace Package;
            public sealed class ExportRow
            {
                public string Plate { get; set; } = null!;
            }
            public static class Export
            {
                public static ExportRow One(string p) { var r = new ExportRow { Plate = p }; r.Plate = p + "!"; return r; }
            }
            """;

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new NullForgivenInitializerAnalyzer(), new RecordFromClassCodeFixProvider(), "RASK199", source);

        Assert.False(offered);
    }
}
