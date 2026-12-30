using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK244 — an aggregate or entity holds the two ends of one range of days as two properties, <c>ValidFrom</c> and
///     <c>ValidTo</c> of <c>DateOnly</c> (or of one <c>Day</c> type), where one <c>DateRange</c> would keep them in order
///     and say what is in the range.
/// </summary>
/// <remarks>
///     A suggestion (Info): the two columns stay as they are — a date range stores its ends as <c>ValidFrom</c> and
///     <c>ValidTo</c> — so adopting it moves no data. Reported once, on the <c>From</c> end.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RangePairAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK244: Two properties are the ends of one range.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public DateOnly ValidFrom { get; private set; }   // RASK244
    ///
    ///     public DateOnly ValidTo { get; private set; }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public DateRange Valid { get; private set; }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask244 = new(
        "RASK244",
        "Two properties are the ends of one range",
        "'{0}.{1}' and '{2}' are the two ends of one range of days — hold them as one 'public {3} {4} {{ get; private set; }}', "
        + "stored in the same two columns",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A pair of properties XFrom and XTo (or From and To) of DateOnly, or of one Day type, is a range of days: a "
                     + "DateRange holds both ends, refuses an end before the start, and answers Contains and Overlaps in C# and "
                     + "in SQL. It is stored as XFrom and XTo, the columns the pair has now.",
        helpLinkUri: DiagnosticHelp.Link("RASK244"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask244);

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
            DayOf(from.Type) is not { } end)
        {
            return;
        }

        var name = from.Name.Substring(0, from.Name.Length - "From".Length);
        var to = from.ContainingType.GetMembers(name + "To").OfType<IPropertySymbol>().FirstOrDefault();
        if (to is null || DayOf(to.Type) is not { } toEnd || !SymbolEqualityComparer.Default.Equals(end, toEnd))
        {
            return;
        }

        var optional = IsOptional(from.Type) && IsOptional(to.Type);
        context.ReportDiagnostic(Diagnostic.Create(
            Rask244,
            from.Locations.FirstOrDefault(),
            from.ContainingType.Name,
            from.Name,
            to.Name,
            optional ? "DateRange?" : "DateRange",
            name.Length == 0 ? "Dates" : name));
    }

    // The day an end holds — DateOnly, or an app's Day type — without its nullability; null for any other type.
    private static ITypeSymbol? DayOf(ITypeSymbol type)
    {
        var held = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
        if (held is not INamedTypeSymbol named)
        {
            return null;
        }

        var isDate = named is { Name: "DateOnly", ContainingNamespace.Name: "System", ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true };
        return isDate || string.Equals(AggregateShape.DeclaredValueBaseOf(named), "Day", System.StringComparison.Ordinal) ? named : null;
    }

    private static bool IsOptional(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated ||
        type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
}
