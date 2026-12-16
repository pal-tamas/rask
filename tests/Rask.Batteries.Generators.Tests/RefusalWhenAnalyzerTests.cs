using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK373: <c>if (cond) throw new X();</c> over a refusal class that says nothing but its sentence.</summary>
public class RefusalWhenAnalyzerTests
{
    private const string Source = """
        using System;
        using Rask;
        using Rask.Wire;
        namespace Land;
        public static class Texts
        {
            public const string Closed = "The period is closed.";
            public const string EndsBeforeStart = "The last day is before the first.";
        }
        public sealed class PeriodClosed : Conflict
        {
            public override string Sentence => Texts.Closed;
        }
        public sealed class Locked : Conflict
        {
            public override string Sentence => "Locked.";
        }
        public sealed class EndsBeforeStart() : UnprocessableContent([new FieldFailure(Texts.EndsBeforeStart, [nameof(Parcel.LastDay)])])
        {
            public override string Sentence => Texts.EndsBeforeStart;
        }
        public sealed class Parcel
        {
            public bool Closed { get; private set; }
            public int LastDay { get; private set; }
            public void Close()
            {
                if (Closed) throw new PeriodClosed();
                if (LastDay == 0)
                {
                    throw new Locked();
                }
                Closed = true;
            }
            public void SetDays(int firstDay, int lastDay)
            {
                if (lastDay < firstDay) throw new EndsBeforeStart();
                LastDay = lastDay;
            }
            public void Shorten(int days)
            {
                if (LastDay - days < 0) throw new EndsBeforeStart();
                LastDay -= days;
            }
        }
        """;

    [Fact]
    public async Task An_if_that_throws_a_class_saying_only_its_sentence_is_a_RASK373_suggestion()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), Source);

        var flagged = diagnostics.Select(static d => d.Flagged().Split('\n')[0].Trim()).ToList();

        Assert.Equal(
            ["if (Closed) throw new PeriodClosed();", "if (LastDay == 0)", "if (lastDay < firstDay) throw new EndsBeforeStart();", "if (LastDay - days < 0) throw new EndsBeforeStart();"],
            flagged);
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
        Assert.StartsWith("'if (…) throw new PeriodClosed();' says what 'Conflict.When(…)' says", diagnostics[0].GetMessage(), StringComparison.Ordinal);
        Assert.Equal(["Conflict", "Conflict", "UnprocessableContent", "UnprocessableContent"], diagnostics.Select(static d => d.Properties[RefusalWhenAnalyzer.ShapeProperty]));
    }

    [Fact]
    public async Task A_field_refusal_is_named_through_the_steps_parameter_or_else_the_member_the_form_shows()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), Source);

        var fields = diagnostics.Where(static d => d.Properties.ContainsKey(RefusalWhenAnalyzer.FieldProperty))
            .Select(static d => d.Properties[RefusalWhenAnalyzer.FieldProperty]);

        Assert.Equal(["lastDay", "LastDay"], fields);
    }

    [Theory]
    [InlineData("if (Closed) throw new PeriodClosed(); else Closed = true;")]
    [InlineData("if (Find() is not { } found) throw new PeriodClosed();")]
    [InlineData("if (Closed) throw new Said(\"No.\");")]
    [InlineData("if (Closed) throw new Twice();")]
    [InlineData("if (Closed) { Closed = false; throw new PeriodClosed(); }")]
    [InlineData("if (Closed) throw new Caught();")]
    [InlineData("if (Closed) throw new Open();")]
    public async Task An_if_the_call_could_not_say_the_same_is_not_reported(string written)
    {
        var source = $$"""
            using System;
            using Rask;
            namespace Land;
            public sealed class PeriodClosed : Conflict { public override string Sentence => "Closed."; }
            public sealed class Said(string sentence) : Conflict { public override string Sentence => sentence; }
            public sealed class Twice : Conflict
            {
                public override string Sentence => "Twice.";
                public int Times => 2;
            }
            public sealed class Caught : Conflict { public override string Sentence => "Caught."; }
            public class Open : Conflict { public override string Sentence => "Open."; }
            public sealed class Parcel
            {
                public bool Closed { get; private set; }
                public void Close()
                {
                    {{written}}
                }
                private static string? Find() => null;
                public static string Handle(Action step)
                {
                    try { step(); return ""; }
                    catch (Caught refused) { return refused.Sentence; }
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_field_no_name_at_the_throw_site_reaches_is_not_reported()
    {
        const string source = """
            using Rask;
            using Rask.Wire;
            namespace Land;
            public sealed class NoDriver() : UnprocessableContent([new FieldFailure("Pick a driver.", ["DriverId"])])
            {
                public override string Sentence => "Pick a driver.";
            }
            public static class Pairing
            {
                public static void Pair(int? driver)
                {
                    if (driver is null) throw new NoDriver();
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_warned_about_a_class_the_call_would_say()
    {
        var strict = StrictConfig.Severity("RASK373");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new RefusalWhenAnalyzer(), Source, options => options.WithSpecificDiagnosticOptions([new("RASK373", strict)]));

        Assert.Equal(ReportDiagnostic.Warn, strict);
        Assert.Equal(4, diagnostics.Count);
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
    }
}
