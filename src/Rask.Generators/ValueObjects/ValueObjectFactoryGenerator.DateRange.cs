using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators;

// Rask's DateRange, and a range an app derives from it — `public sealed partial record RefundPeriod : DateRange { … }`:
// its members are DateRange's From and To, two DateOnly, so every generated member takes those two in that order, as
// it would a positional record's. The record states no constructor, so a derived one's half writes the one that hands
// both ends to DateRange; and it hides DateRange's own Create, CreateOptional, __Field and __Draft with its own, `new`.
// Its field is a Range of two days, which Ui.Field draws as two date pickers under one label.
public sealed partial class ValueObjectFactoryGenerator
{
    private const string DateOnlyType = "global::System.DateOnly";

    /// <summary>What the generated half of a date range is written from.</summary>
    /// <param name="Derived">Whether it is an app's range derived from DateRange, not Rask's DateRange itself.</param>
    /// <param name="Constructor">Whether the derived record declares no constructor of its own, so its half writes it.</param>
    private sealed record DateRangeShape(bool Derived, bool Constructor)
    {
        // From and To, as every generated member takes them.
        public static readonly EquatableArray<Parameter> Parameters = new(
        [
            new Parameter("From", DateOnlyType, DateOnlyType + "?", false, true, false, true),
            new Parameter("To", DateOnlyType, DateOnlyType + "?", false, true, false, true),
        ]);

        public static DateRangeShape? Of(INamedTypeSymbol type, RecordDeclarationSyntax node)
        {
            if (!AggregateShape.IsDateRange(type))
            {
                return null;
            }

            var derived = !IsRaskDateRange(type);
            var constructor = derived && node.ParameterList is null &&
                              !type.InstanceConstructors.Any(static c => !c.IsImplicitlyDeclared && c.Parameters.Length == 2);
            return new DateRangeShape(derived, constructor);
        }
    }

    // Rask's own DateRange: the one value object that is not sealed, so an app's range with rules of its own derives from it.
    private static bool IsRaskDateRange(INamedTypeSymbol type) =>
        type is { Name: "DateRange", ContainingType: null } &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Values", System.StringComparison.Ordinal);

    // `new ` before a static member a derived range shares with DateRange by signature — or a derived moment or day with
    // Moment or Day — so it hides it on purpose.
    private static string Hides(ValueObject value) => HidesBase(value) ? "new " : "";

    private static bool HidesBase(ValueObject value) => value.DateRange is { Derived: true } || value.Held == HeldBase.Derived;

    // What TryCreate's result is caught in: `var`, or a derived range's (moment's, day's) own type, which the base's
    // TryCreate (a result of the base) would otherwise make ambiguous.
    private static string Made(ValueObject value) => HidesBase(value) ? value.FullyQualifiedName + "?" : "var";

    // `public RefundPeriod(DateOnly From, DateOnly To) : base(From, To) { }` — what the positional parameters of any
    // other value object are; Create makes it through here, EF Core and System.Text.Json bind to it.
    private static void AppendDateRangeConstructor(StringBuilder s, ValueObject value)
    {
        if (value.DateRange is not { Constructor: true })
        {
            return;
        }

        s.Append("    /// <summary>Holds the two days, checked as it is made; <c>").Append(value.Name)
            .AppendLine(".Create</c> is the way to make one.</summary>");
        s.AppendLine("    /// <param name=\"From\">The first day.</param>");
        s.AppendLine("    /// <param name=\"To\">The last day, included.</param>");
        s.Append("    public ").Append(value.Name).Append('(').Append(DateOnlyType).Append(" From, ").Append(DateOnlyType).AppendLine(" To)");
        s.AppendLine("        : base(From, To)");
        s.AppendLine("    {");
        s.AppendLine("    }");
        s.AppendLine();
    }

    // A Range of two days, From to To: Ui.Field.Bind(() => m.Dates) draws a date picker for each, a backwards end said
    // under the second.
    private static void AppendDateRangeField(StringBuilder s, ValueObject value)
    {
        s.AppendLine();
        s.AppendLine("    /// <summary>What a control bound to it is told: a range of two days, <c>From</c> and <c>To</c>.</summary>");
        s.AppendLine(Hidden);
        s.Append("    public static ").Append(Hides(value)).Append(FieldShapeType).Append(" __Field => new ").Append(FieldShapeType).Append('(')
            .Append(FieldKindType).Append(".Range, Start: \"From\", End: \"To\", Ends: ").Append(FieldKindType).AppendLine(".Day);");
    }
}
