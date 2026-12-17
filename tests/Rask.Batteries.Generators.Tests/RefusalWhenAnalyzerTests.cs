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

    [Fact]
    public async Task A_sentence_read_from_a_static_member_and_a_field_named_by_a_member_chain_are_reported()
    {
        const string source = """
            using Rask;
            using Rask.Wire;
            namespace Land;
            public static class Texts
            {
                public const string A = "A.";
                public static string B => "B.";
                public static readonly string C = "C.";
            }
            public sealed class ByProperty : Conflict { public override string Sentence => Texts.B; }
            public sealed class ByField : Conflict { public override string Sentence => Texts.C; }
            public sealed class Named : Conflict { public override string Sentence => "Named."; }
            public sealed class BadValue() : UnprocessableContent([new FieldFailure(Texts.A, ["Value"])]) { public override string Sentence => Texts.A; }
            public sealed class BadEvent() : UnprocessableContent([new FieldFailure(Texts.A, ["Event"])]) { public override string Sentence => Texts.A; }
            public sealed class BadSize() : UnprocessableContent([new FieldFailure(Texts.A, ["Detail.Size"])]) { public override string Sentence => Texts.A; }
            public sealed class Detail { public int Size { get; set; } }
            public sealed class Slip
            {
                public int Value;
                public int Event;
                public Detail Detail { get; } = new();
                public string Label => nameof(Named);
                public void Check(bool a, bool b, bool c, bool d, bool e, bool f)
                {
                    if (a) throw new ByProperty();
                    if (b) throw new ByField();
                    if (c) throw new BadValue();
                    if (d) throw new BadEvent();
                    if (e) throw new BadSize();
                    if (f) throw new Named();
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), source);

        Assert.Equal(6, diagnostics.Count);
        Assert.Equal(["Value", "Event", "Detail.Size"], diagnostics.Where(static d => d.Properties.ContainsKey(RefusalWhenAnalyzer.FieldProperty)).Select(static d => d.Properties[RefusalWhenAnalyzer.FieldProperty]));
    }

    [Fact]
    public async Task A_refusal_class_that_says_more_than_its_sentence_is_not_reported()
    {
        const string source = """
            using Rask;
            using Rask.Wire;
            namespace Land;
            public static class Texts
            {
                public const string A = "A.";
                public static int Number => 1;
                public static string Sum => "S" + "T";
            }
            public partial class Parted : Conflict { public override string Sentence => "P."; }
            public sealed class Generic<T> : Conflict { public override string Sentence => "G."; }
            public sealed class Marked : Conflict { [System.Obsolete] public override string Sentence => "M."; }
            public sealed class Block : Conflict { public override string Sentence { get { return "B."; } } }
            public sealed class Concat : Conflict { public override string Sentence => "a" + "b"; }
            public sealed class Computed : Conflict { public override string Sentence => Texts.Sum.ToUpper(); }
            public sealed class Numbered : Conflict { public override string Sentence => Texts.Number.ToString(); }
            public sealed class Wrongly : Conflict { public sealed override string Sentence => "W."; }
            public sealed class Other { public string Sentence => "O."; }
            public sealed class Method : Conflict { public override string Sentence => "M."; public void Go() { } }
            public sealed class Two() : UnprocessableContent([new FieldFailure("T.", ["F"]), new FieldFailure("T.", ["G"])]) { public override string Sentence => "T."; }
            public sealed class Other2() : UnprocessableContent([new FieldFailure("X.", ["F"])]) { public override string Sentence => "Y."; }
            public sealed class Spaced() : UnprocessableContent([new FieldFailure("S.", ["a b"])]) { public override string Sentence => "S."; }
            public sealed class Named() : UnprocessableContent([new FieldFailure("N.", ["F"], ["x"])]) { public override string Sentence => "N."; }
            public sealed class Dotted() : UnprocessableContent([new FieldFailure("D.", [Texts.A])]) { public override string Sentence => "D."; }
            public sealed class Keyword() : UnprocessableContent([new FieldFailure("K.", ["class"])]) { public override string Sentence => "K."; }
            public sealed class Empty() : UnprocessableContent([new FieldFailure("E.", [""])]) { public override string Sentence => "E."; }
            public sealed class Many() : UnprocessableContent([new FieldFailure("M.", ["F", "G"])]) { public override string Sentence => "M."; }
            public sealed class Kinded() : UnprocessableContent([new FieldFailure("Q.", ["Kind.SumInvoice"])]) { public override string Sentence => "Q."; }
            public sealed class InStruct() : UnprocessableContent([new FieldFailure("I.", ["Day"])]) { public override string Sentence => "I."; }
            public sealed class Staticked() : UnprocessableContent([new FieldFailure("J.", ["Pick.Value"])]) { public override string Sentence => "J."; }
            public enum Kind { SumInvoice }
            public static class Pick { public static int Value => 1; }
            public struct Slot
            {
                public int Day;
                public void Check(bool a, bool b) { if (a) throw new InStruct(); }
            }
            public sealed class Site
            {
                public int Day;
                public void Check(bool a, bool b, bool c, bool d, bool e, bool f, bool g, bool h, bool i, bool j, bool k, bool l, bool m, bool n, bool o, bool p, bool q, bool r, bool s)
                {
                    if (a) throw new Parted();
                    if (b) throw new Marked();
                    if (c) throw new Block();
                    if (d) throw new Concat();
                    if (e) throw new Computed();
                    if (f) throw new Numbered();
                    if (g) throw new Wrongly();
                    if (h) throw new Method();
                    if (i) throw new Two();
                    if (j) throw new Other2();
                    if (k) throw new Spaced();
                    if (l) throw new Named();
                    if (m) throw new Dotted();
                    if (n) throw new Keyword();
                    if (o) throw new Empty();
                    if (p) throw new Many();
                    if (q) throw new Kinded();
                    if (r) throw new Staticked();
                    if (s) throw new Generic<int>();
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_class_named_as_a_type_in_a_catch_a_typeof_or_a_qualified_name_is_not_reported()
    {
        const string source = """
            using System;
            using Rask;
            namespace Land;
            public sealed class Qualified : Conflict { public override string Sentence => "Q."; }
            public sealed class Typed : Conflict { public override string Sentence => "T."; }
            public sealed class Site
            {
                public void Check(bool a, bool b)
                {
                    if (a) throw new Qualified();
                    if (b) throw new Typed();
                }
                public Type Of() => typeof(Typed);
                public bool Is(Exception e) => e is Land.Qualified;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new RefusalWhenAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
