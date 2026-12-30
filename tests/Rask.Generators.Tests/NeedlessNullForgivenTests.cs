using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK199: a member started as <c>= null!</c> that needs none, and its quick-fix.</summary>
public class NeedlessNullForgivenTests
{
    private const string Source = """
        using Rask.Data;
        using Rask.Values;
        namespace Package;
        public sealed partial record ChipValidity(string Value) : Text(Value, MaxLength: 20)
        {
            public static ChipValidity Create(string Value, string? field = null) => new(Value);
        }
        public sealed class Chip : Aggregate<int>
        {
            public ChipValidity Valid { get; private set; } = null!;   // set by For
            public string Code { get; init; } = default!;
            public string Note { get; set; } = null!;
            public static Chip For(ChipValidity valid) => new() { Valid = valid, Code = "c", Note = "n" };
        }
        """;

    [Fact]
    public async Task A_private_or_init_member_of_an_aggregate_started_as_null_forgiven_is_RASK199()
    {
        var found = await CodeFixHarness.AnalyzerDiagnosticsAsync(new NullForgivenInitializerAnalyzer(), Source, "Rask.Data");

        Assert.Equal(["Valid", "Code", "Note"], found.Where(static d => d.Id == "RASK199").OrderBy(static d => d.Location.SourceSpan.Start).Select(static d => d.GetMessage().Split('\'')[1]));
        Assert.All(found, static d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        Assert.Equal("Required,Nullable", found.Single(static d => d.GetMessage().StartsWith("'Note'", StringComparison.Ordinal)).Properties["Fix"]);
    }

    [Fact]
    public async Task The_RASK199_fix_all_removes_every_null_forgiven_initializer_and_keeps_the_comment()
    {
        var source = Source.Replace("public string Note { get; set; } = null!;", "public string Note { get; set; } = \"\";", StringComparison.Ordinal);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new NullForgivenInitializerAnalyzer(), new NullForgivenInitializerCodeFixProvider(), "RASK199", source, "Rask.Data");

        Assert.Contains("public ChipValidity Valid { get; private set; }   // set by For", fixed_, StringComparison.Ordinal);
        Assert.Contains("public string Code { get; init; }\n", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("public string Note { get; set; } = \"\";", fixed_, StringComparison.Ordinal);
    }
}
