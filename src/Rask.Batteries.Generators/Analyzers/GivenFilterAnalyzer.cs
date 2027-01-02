using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK394 — a filter by a value that may be missing, <c>.Where(company, (d, company) =&gt; …)</c>, handed one that never is. Left out, such a
///     filter lets every row through, so it is for what a reader may leave out alone.
/// </summary>
/// <remarks>
///     A text may be blank and a list empty, so either is a value that may be missing whatever its type says. A number, a date or an id that is
///     there does not compile as the value; the sentence is said beside the compiler's.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GivenFilterAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK394";

    /// <summary>RASK394: A filter's value can never be missing.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record Desk(string Value) : Text(Value);
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public Desk Desk { get; private set; }
    /// }
    ///
    /// public static class Orders
    /// {
    ///     public static ModelQuery<OrderRead> Of(Desk desk) => Order.Where(desk, (o, d) => o.Desk == d);   // RASK394
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record Desk(string Value) : Text(Value);
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public Desk Desk { get; private set; }
    /// }
    ///
    /// public static class Orders
    /// {
    ///     public static ModelQuery<OrderRead> Of(Desk desk) => Order.Where(o => o.Desk == desk);
    ///
    ///     // One the reader may leave out: every order then.
    ///     public static ModelQuery<OrderRead> Shown(Desk? desk) => Order.Where(desk, (o, d) => o.Desk == d);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask394 = new(
        Id,
        "A filter's value can never be missing",
        "'{0}' is always there, and this filter is for a value that may be missing, when it lets every row through — write a plain Where: .Where({1} => …)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Where(value, (row, value) => …) filters nothing while the value is null, a blank text or an empty list: a filter the reader "
                     + "may leave out. What a row must always meet is a plain Where(row => …), which nothing leaves out.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask394);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.ListQueryableExtensions") is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (call is not
            {
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Where" },
                ArgumentList.Arguments: { Count: 2 } handed,
            }
            || handed[1].Expression is not ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: { Count: 2 } parameters })
        {
            return;
        }

        // A number that is there binds to none of them: the ones it was tried on say whose the call is.
        var symbols = context.SemanticModel.GetSymbolInfo(call, context.CancellationToken);
        if (!(symbols.Symbol is { } bound ? IsGivenFilter(bound) : symbols.CandidateSymbols.Any(IsGivenFilter)))
        {
            return;
        }

        var value = handed[0].Expression;
        var type = context.SemanticModel.GetTypeInfo(value, context.CancellationToken);
        if (type.Type is not { } given || IsMissable(given, type.Nullability.FlowState, context.Compilation))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask394, value.GetLocation(), value.ToString(), parameters[0].Identifier.ValueText));
    }

    private static bool IsMissable(ITypeSymbol type, NullableFlowState state, Compilation compilation) =>
        type.TypeKind == TypeKind.Error
        || type.SpecialType == SpecialType.System_String
        || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
        || (type.IsReferenceType && state != NullableFlowState.NotNull)
        || compilation.ClassifyConversion(type, compilation.GetSpecialType(SpecialType.System_Collections_IEnumerable)).IsImplicit;

    // Rask's own three, on a query, on what it was projected to, on any query of rows, and as a read face generates them onto its aggregate.
    private static bool IsGivenFilter(ISymbol symbol) =>
        symbol is IMethodSymbol { Name: "Where" } method
        && (method.ReducedFrom ?? method).Parameters is { Length: >= 2 } parameters
        && string.Equals(parameters[parameters.Length - 2].Name, "value", System.StringComparison.Ordinal)
        && string.Equals(parameters[parameters.Length - 1].Name, "predicate", System.StringComparison.Ordinal);
}
