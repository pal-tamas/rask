using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK135 — a query compares one <c>BelongsTo</c> with another held outside it: <c>Where(f =&gt; f.Vehicle == other.Vehicle)</c>,
///     <c>f.Vehicle == (BelongsTo&lt;Vehicle&gt;)id</c>. Two references of the query's rows — <c>t.Vehicle == o.Vehicle</c> — are
///     two columns, and are not reported.
/// </summary>
/// <remarks>
///     A reference in a query is its column only where it is compared with an id — the typed id's generated <c>==</c> keeps
///     the id an id, which the query takes as a parameter of the column's type. A reference on the other side reaches the
///     query as an object no database holds, and the query fails when it runs; this says so where it is written.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReferenceComparisonAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK135: A query compares a BelongsTo with another reference.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer>? Customer { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static IQueryable<Order> SameCustomer(IQueryable<Order> q, Order other) =>
    ///         q.Where(o => o.Customer == other.Customer);   // RASK135
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer>? Customer { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static IQueryable<Order> SameCustomer(IQueryable<Order> q, Order other)
    ///     {
    ///         var customer = other.Customer?.Id;
    ///         return q.Where(o => o.Customer == customer);
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask135 = new(
        "RASK135",
        "A query compares a BelongsTo with another reference",
        "'{0}' compares two references in a query, which no database can translate — compare the reference with the id, "
        + "either side first: '{1} == {2}Id'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "In a query a BelongsTo is read as its column only where it is compared with an id (or null): "
                     + "Where(f => f.Vehicle == vehicleId). Compared with another reference, the other side reaches the "
                     + "query as an object no database holds, and the query fails when it runs. Compare with the id the "
                     + "reference holds — other.Vehicle?.Id, read before the query — instead.",
        helpLinkUri: DiagnosticHelp.Link("RASK135"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask135);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(BelongsToShape.MetadataName) is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var comparison = (BinaryExpressionSyntax)context.Node;
        if (IsNothing(comparison.Left) || IsNothing(comparison.Right) ||
            Reference(comparison.Left, context) is null || Reference(comparison.Right, context) is not { } target ||
            (OfRow(comparison.Left, context.SemanticModel) && OfRow(comparison.Right, context.SemanticModel)) ||
            !InQuery(comparison, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        // The side that is a reference of its own, not one converted to: `vehicle == f.Vehicle` reads `f.Vehicle == vehicleId`.
        var column = Held(comparison.Left, context) || !Held(comparison.Right, context) ? comparison.Left : comparison.Right;
        context.ReportDiagnostic(Diagnostic.Create(
            Rask135, comparison.GetLocation(), comparison.ToString(), column.ToString(), Camel(target.Name)));
    }

    private static bool Held(ExpressionSyntax side, SyntaxNodeAnalysisContext context) =>
        side is not CastExpressionSyntax &&
        context.SemanticModel.GetTypeInfo(side, context.CancellationToken).Type is { } type && BelongsToShape.TargetOf(type) is not null;

    private static INamedTypeSymbol? Reference(ExpressionSyntax side, SyntaxNodeAnalysisContext context) =>
        context.SemanticModel.GetTypeInfo(side, context.CancellationToken) is { Type: { } type } info
            ? BelongsToShape.TargetOf(info.ConvertedType ?? type) ?? BelongsToShape.TargetOf(type)
            : null;

    // `t.Vehicle`, `o.Vehicle`: a reference read off a row of the query — a lambda's parameter — which the query reads as
    // its column, so two of them compare as two columns.
    private static bool OfRow(ExpressionSyntax side, SemanticModel model)
    {
        var at = side;
        while (at is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax or MemberAccessExpressionSyntax)
        {
            at = at switch
            {
                ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
                PostfixUnaryExpressionSyntax suppressed => suppressed.Operand,
                _ => ((MemberAccessExpressionSyntax)at).Expression,
            };
        }

        return at != side && model.GetSymbolInfo(at).Symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.LambdaMethod or MethodKind.AnonymousFunction } };
    }

    private static bool IsNothing(ExpressionSyntax side) =>
        side.IsKind(SyntaxKind.NullLiteralExpression) || side.IsKind(SyntaxKind.DefaultLiteralExpression) || side is DefaultExpressionSyntax;

    // Inside a lambda the compiler turns into an expression tree: what a query is written as.
    internal static bool InQuery(SyntaxNode node, SemanticModel model, System.Threading.CancellationToken cancellationToken) =>
        node.Ancestors().OfType<LambdaExpressionSyntax>().Any(lambda =>
            model.GetTypeInfo(lambda, cancellationToken).ConvertedType is INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } type &&
            string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Linq.Expressions", StringComparison.Ordinal));

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);
}
