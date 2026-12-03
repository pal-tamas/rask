using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK225 — an aggregate or entity holds the two ends of one range as two properties, <c>RefundFrom</c> and
///     <c>RefundTo</c> of a <c>Day</c> (or a <c>Moment</c>) type, where one <c>DayRange</c> (<c>MomentRange</c>) value
///     object would keep them in order and say what is in the range.
/// </summary>
/// <remarks>
///     A suggestion (Info): the two columns stay as they are — a range stores its ends as <c>RefundFrom</c> and
///     <c>RefundTo</c> — so adopting it moves no data. Reported once, on the <c>From</c> end.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RangePairAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rask225 = new(
        "RASK225",
        "Two properties are the ends of one range",
        "'{0}.{1}' and '{2}' are the two ends of one range — hold them as one value object, "
        + "'public sealed partial record {3} : {4}<{5}>;' in a property '{6}', stored in the same two columns",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A pair of properties XFrom and XTo (or From and To) of one Day or Moment type is a range: a DayRange "
                     + "or MomentRange value object holds both ends, refuses an end before the start, and answers "
                     + "Contains and Overlaps in C# and in SQL. It is stored as XFrom and XTo, the columns the pair has now.",
        helpLinkUri: DiagnosticHelp.Link("RASK225"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask225);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.Property);
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var from = (IPropertySymbol)context.Symbol;
        if (from is not { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public } ||
            !from.Name.EndsWith("From", System.StringComparison.Ordinal) ||
            !AggregateShape.IsEntity(from.ContainingType) ||
            EndKind(from.Type) is not (string kind, INamedTypeSymbol end))
        {
            return;
        }

        var name = from.Name.Substring(0, from.Name.Length - "From".Length);
        var to = from.ContainingType.GetMembers(name + "To").OfType<IPropertySymbol>().FirstOrDefault();
        if (to is null || EndKind(to.Type) is not (_, INamedTypeSymbol toEnd) || !SymbolEqualityComparer.Default.Equals(end, toEnd))
        {
            return;
        }

        var property = name.Length == 0 ? "Period" : name;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask225,
            from.Locations.FirstOrDefault(),
            from.ContainingType.Name,
            from.Name,
            to.Name,
            property + (string.Equals(kind, "DayRange", System.StringComparison.Ordinal) ? "Days" : "Time"),
            kind,
            end.Name,
            property));
    }

    // The range base a Day or Moment type's ends make, and the end type itself; null for any other type.
    private static (string Kind, INamedTypeSymbol End)? EndKind(ITypeSymbol type)
    {
        if (type.WithNullableAnnotation(NullableAnnotation.NotAnnotated) is not INamedTypeSymbol held)
        {
            return null;
        }

        return AggregateShape.DeclaredValueBaseOf(held) switch
        {
            "Day" => ("DayRange", held),
            "Moment" => ("MomentRange", held),
            _ => null,
        };
    }
}
