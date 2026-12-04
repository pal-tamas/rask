using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators;

// A range declared from DayRange or MomentRange — `public sealed partial record RefundWindow : DayRange<RegistrationDay>;`:
// its members are its base's From and To, each of the day (moment) type it names. The record states nothing else, so its
// half here holds the constructor that hands both ends to the base, Create/TryCreate/CreateOptional over the ends' own
// type (the members every value object gets) and again over the value each end holds — a DateOnly, a UTC DateTime —
// making each end through its own TryCreate, a refusal of its type said under `From` or `To`; and its field, a Range of
// the ends' kind, which Ui.Field draws as two pickers under one label.
public sealed partial class ValueObjectFactoryGenerator
{
    /// <summary>What the generated half of a range is written from.</summary>
    /// <param name="End">The ends' type, fully qualified: <c>global::Fleet.RegistrationDay</c>.</param>
    /// <param name="Held">The value an end holds: <c>global::System.DateOnly</c>, or <c>global::System.DateTime</c> for a moment.</param>
    /// <param name="Kind">The field kind of an end: <c>Day</c> or <c>Moment</c>.</param>
    /// <param name="Constructor">Whether the record declares no constructor of its own, so the generated half writes it.</param>
    /// <param name="Parameters">From and To, as every generated member takes them.</param>
    private sealed record RangeShape(string End, string Held, string Kind, bool Constructor, EquatableArray<Parameter> Parameters)
    {
        public static RangeShape? Of(INamedTypeSymbol type, RecordDeclarationSyntax node)
        {
            if (AggregateShape.RangeEndOf(type) is not { } end)
            {
                return null;
            }

            var name = end.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var moment = string.Equals(AggregateShape.DeclaredValueBaseOf(type), "MomentRange", System.StringComparison.Ordinal);
            var constructor = node.ParameterList is null &&
                              !type.InstanceConstructors.Any(static c => !c.IsImplicitlyDeclared && c.Parameters.Length == 2);
            return new RangeShape(
                name,
                moment ? "global::System.DateTime" : "global::System.DateOnly",
                moment ? "Moment" : "Day",
                constructor,
                new EquatableArray<Parameter>(
                [
                    new Parameter("From", name, name + "?", false, false, false, false),
                    new Parameter("To", name + "?", name + "?", false, false, true, false),
                ]));
        }
    }

    // `public RefundWindow(RegistrationDay From, RegistrationDay? To) : base(From, To) { }` — what the positional
    // parameters of any other value object are; Create makes it through here, EF Core and System.Text.Json bind to it.
    private static void AppendRangeConstructor(StringBuilder s, ValueObject value)
    {
        if (value.Range is not { Constructor: true } range)
        {
            return;
        }

        s.Append("    /// <summary>Holds the two ends, checked as it is made; <c>").Append(value.Name)
            .AppendLine(".Create</c> is the way to make one.</summary>");
        s.AppendLine("    /// <param name=\"From\">The start.</param>");
        s.AppendLine("    /// <param name=\"To\">The end, or null for a range open at its end.</param>");
        s.Append("    public ").Append(value.Name).Append('(').Append(range.End).Append(" From, ").Append(range.End)
            .AppendLine("? To)");
        s.AppendLine("        : base(From, To)");
        s.AppendLine("    {");
        s.AppendLine("    }");
        s.AppendLine();
    }

    // Create, TryCreate and CreateOptional over the values the ends hold: `RefundWindow.Create(from, to)` with two
    // DateOnly, as a command carries them.
    private static void AppendRangeFromHeld(StringBuilder s, ValueObject value)
    {
        if (value.Range is not { } range)
        {
            return;
        }

        var name = value.Name;
        var held = range.Held;
        s.AppendLine();
        s.Append("    /// <summary>A <see cref=\"").Append(name).Append("\" /> from the values its ends hold, once each end's rules and the range's accept them.</summary>");
        s.AppendLine();
        AppendEndParameters(s);
        AppendFieldParameter(s);
        s.AppendLine("    /// <returns>The value, its rules met.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Cqrs.RaskValidationException\">A rule refuses it: an end's under that end.</exception>");
        s.Append("    public static ").Append(name).Append(" Create(").Append(held).Append(" From, ").Append(held).AppendLine("? To, string? field = null) =>");
        s.Append("        TryCreate(From, To, out var __made, out var __problems) ? __made : throw ").Append(Rules).AppendLine(".Refused(__problems, field);");
        AppendRangeTryCreate(s, name, range);
        AppendRangeCreateOptional(s, name, held);
    }

    private static void AppendRangeTryCreate(StringBuilder s, string name, RangeShape range)
    {
        var held = range.Held;
        s.AppendLine();
        s.Append("    /// <summary>A <see cref=\"").Append(name).AppendLine("\" /> from the values its ends hold, or what the rules say against it — never an exception for a refusal.</summary>");
        AppendEndParameters(s);
        s.AppendLine("    /// <param name=\"result\">The value when the rules accept it; otherwise null.</param>");
        s.AppendLine("    /// <param name=\"problems\">What the rules say against it, an end's under <c>From</c> or <c>To</c>; empty when they accept it.</param>");
        s.AppendLine("    /// <returns>Whether the rules accept it.</returns>");
        s.Append("    public static bool TryCreate(").Append(held).Append(" From, ").Append(held)
            .Append("? To, [global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ").Append(name).Append("? result, out ")
            .Append(ProblemList).AppendLine(" problems)");
        s.AppendLine("    {");
        s.Append("        using var __attempt = ").Append(Rules).AppendLine(".Attempt();");
        s.Append("        var __from = ").Append(Rules).Append(".End<").Append(range.End).Append(", ").Append(held).Append(">(")
            .Append(range.End).AppendLine(".TryCreate, From, \"From\");");
        s.Append("        var __to = To is { } __last ? ").Append(Rules).Append(".End<").Append(range.End).Append(", ").Append(held).Append(">(")
            .Append(range.End).AppendLine(".TryCreate, __last, \"To\") : null;");
        s.Append("        var __made = __from is null || (To is not null && __to is null) ? null : new ").Append(name).AppendLine("(__from, __to);");
        s.AppendLine("        problems = __attempt.Problems;");
        s.AppendLine("        result = problems.Count == 0 ? __made : null;");
        s.AppendLine("        return result is not null;");
        s.AppendLine("    }");
    }

    private static void AppendRangeCreateOptional(StringBuilder s, string name, string held)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>Nothing when neither end is given; the start required when only the end is; otherwise <see cref=\"Create\" />.</summary>");
        AppendEndParameters(s);
        AppendFieldParameter(s);
        s.AppendLine("    /// <returns>The value, or null when nothing was given.</returns>");
        s.AppendLine("    /// <exception cref=\"global::Rask.Cqrs.RaskValidationException\">Only the end is given, or a rule refuses it.</exception>");
        s.Append("    public static ").Append(name).Append("? CreateOptional(").Append(held).Append("? From, ").Append(held)
            .AppendLine("? To, string? field = null)");
        s.AppendLine("    {");
        s.AppendLine("        if (From is not { } __first)");
        s.AppendLine("        {");
        s.AppendLine("            if (To is null)");
        s.AppendLine("            {");
        s.AppendLine("                return null;");
        s.AppendLine("            }");
        s.AppendLine();
        s.Append("            throw ").Append(Rules).Append(".Refused([").Append(Rules).AppendLine(".Missing(\"From\")], field);");
        s.AppendLine("        }");
        s.AppendLine();
        s.AppendLine("        return Create(__first, To, field);");
        s.AppendLine("    }");
    }

    private static void AppendEndParameters(StringBuilder s)
    {
        s.AppendLine("    /// <param name=\"From\">The start, as its end type holds it.</param>");
        s.AppendLine("    /// <param name=\"To\">The end, as its end type holds it; null for a range open at its end.</param>");
    }

    // A Range of the ends' kind, From to To: Ui.Field.Bind(() => m.Refund) draws a picker for each, each saying its own
    // message.
    private static void AppendRangeField(StringBuilder s, RangeShape range)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>What a control bound to it is told: a range of two ends, <c>From</c> and <c>To</c>.</summary>");
        s.AppendLine(Hidden);
        s.Append("    public static ").Append(FieldShapeType).Append(" __Field => new ").Append(FieldShapeType).Append('(').Append(FieldKindType)
            .Append(".Range, Start: \"From\", End: \"To\", Ends: ").Append(FieldKindType).Append('.').Append(range.Kind).AppendLine(");");
    }
}
