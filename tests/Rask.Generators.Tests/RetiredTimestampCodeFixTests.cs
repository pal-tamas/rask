using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK368 and its quick-fix: Rask's retired <c>Timestamp</c> is <c>Moment</c> now, written in its place — one at a time
///     or all of a document at once — and the code that did not compile then does. An app's own <c>Timestamp</c>, and a
///     member named so, are left alone.
/// </summary>
public class RetiredTimestampCodeFixTests
{
    private const string Stamped = """
        using System;
        using Rask.Values;

        namespace Shop;

        public sealed class Order
        {
            public Timestamp CreatedAt { get; init; } = Timestamp.Now;

            public Timestamp? ClosedAt { get; init; }

            public static Rask.Values.Timestamp Due(DateTime utc) => Rask.Values.Timestamp.Create(utc);
        }
        """;

    [Fact]
    public async Task RASK368_is_reported_on_every_timestamp_rask_no_longer_has()
    {
        var reported = (await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredTimestampAnalyzer(), Stamped))
            .Where(static d => d.Id == "RASK368").ToList();

        Assert.Equal(5, reported.Count);
        Assert.All(reported, static d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.All(reported, static d => Assert.Contains("'Timestamp' is 'Moment' now", d.GetMessage(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_RASK368_fix_writes_moment_in_place_of_the_timestamp()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredTimestampAnalyzer(), new RetiredTimestampCodeFixProvider(), "RASK368", Stamped);

        // One reported Timestamp became a Moment; the other four are left for their own fix, or Fix all.
        Assert.Equal(1, Occurrences(fixed_, "Moment"));
        Assert.Equal(4, Occurrences(fixed_, "Timestamp"));
    }

    private static int Occurrences(string text, string word) =>
        System.Text.RegularExpressions.Regex.Count(text, @"\b" + word + @"\b");

    [Fact]
    public async Task Fix_all_writes_moment_in_place_of_every_timestamp_and_the_document_compiles()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RetiredTimestampAnalyzer(), new RetiredTimestampCodeFixProvider(), "RASK368", Stamped);

        Assert.Contains("public Moment CreatedAt { get; init; } = Moment.Now;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public Moment? ClosedAt { get; init; }", fixed_, StringComparison.Ordinal);
        Assert.Contains("public static Rask.Values.Moment Due(DateTime utc) => Rask.Values.Moment.Create(utc);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Timestamp", fixed_, StringComparison.Ordinal);
        Assert.Empty(Errors(fixed_));
        Assert.Empty((await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredTimestampAnalyzer(), fixed_)).Where(static d => d.Id == "RASK368"));
    }

    [Fact]
    public async Task An_app_s_own_timestamp_and_a_member_named_so_are_left_alone()
    {
        const string own = """
            using System;
            using Rask.Values;

            namespace Shop;

            public sealed record Timestamp(long Ticks);

            public sealed class LogLine
            {
                public Timestamp At { get; init; } = new(0);

                public DateTime Timestamp { get; init; }

                public DateTime Read(LogLine other) => other.Timestamp;
            }
            """;

        var reported = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredTimestampAnalyzer(), own);

        Assert.DoesNotContain(reported, static d => d.Id == "RASK368");
    }

    [Fact]
    public async Task A_file_that_does_not_reach_rask_values_is_not_told_about_moment()
    {
        const string elsewhere = """
            namespace Shop;

            public sealed class Order
            {
                public Timestamp? CreatedAt { get; init; }
            }
            """;

        var reported = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredTimestampAnalyzer(), elsewhere);

        Assert.DoesNotContain(reported, static d => d.Id == "RASK368");
    }

    private static List<Diagnostic> Errors(string source) =>
        CSharpCompilation.Create(
                "Test",
                [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
                GeneratorDriverFixture.BuildReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
}
