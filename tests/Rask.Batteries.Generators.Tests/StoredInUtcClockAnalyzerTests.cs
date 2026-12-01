using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK167: a moment of the app's own clock written into a column marked StoredInUtc(), which is for external UTC times.</summary>
public class StoredInUtcClockAnalyzerTests
{
    private const string Source = """
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask;
        using Rask.Data;
        using Rask.Values;
        namespace Fleet;
        public sealed partial record ActivityAt(DateTime Value) : Moment(Value);
        public sealed class CardActivity
        {
            public int Id { get; set; }
            public ActivityAt LoadedAt { get; set; } = null!;
            public ActivityAt? RecordedAt { get; set; }

            public static void Configure(EntityTypeBuilder<CardActivity> b) => b.Property(a => a.RecordedAt).StoredInUtc();

            public void FromTheCard(DateTime utcOnTheCard)
            {
                RecordedAt = new ActivityAt(utcOnTheCard);
                LoadedAt = new ActivityAt(Clock.Now.UtcDateTime);
            }

            public void Wrongly() => RecordedAt = new ActivityAt(Clock.Now.UtcDateTime);

            public static CardActivity Made() => new() { RecordedAt = new ActivityAt(DateTime.UtcNow) };
        }
        """;

    [Fact]
    public async Task Each_moment_of_the_app_s_clock_written_into_a_StoredInUtc_member_is_a_RASK167_warning()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new StoredInUtcClockAnalyzer(), Source);

        var flagged = diagnostics.Select(d => d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan)).ToList();

        Assert.Equal(
            ["RecordedAt = new ActivityAt(Clock.Now.UtcDateTime)", "RecordedAt = new ActivityAt(DateTime.UtcNow)"],
            flagged);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        Assert.Contains("'RecordedAt' is marked StoredInUtc()", diagnostics[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_not_marked_StoredInUtc_takes_the_app_s_clock_unflagged()
    {
        var source = Source.Replace(" => b.Property(a => a.RecordedAt).StoredInUtc();", " { }", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new StoredInUtcClockAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_gets_the_app_s_clock_in_a_StoredInUtc_member_as_an_error()
    {
        var strict = StrictConfig.Severity(StoredInUtcClockAnalyzer.Id);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new StoredInUtcClockAnalyzer(), Source, options => options.WithSpecificDiagnosticOptions([new(StoredInUtcClockAnalyzer.Id, strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }
}
