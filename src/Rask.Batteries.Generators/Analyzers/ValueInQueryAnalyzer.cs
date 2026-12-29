using System;
using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK301 — a query reaches into a value object for what the value object says itself:
///     <c>d.Name.Value.Contains(typed)</c> is <c>d.Name.Contains(typed)</c> (and <c>StartsWith</c>, <c>EndsWith</c>) on a
///     <c>Text</c>, and <c>OrderBy(d =&gt; d.Name.Value)</c> is <c>OrderBy(d =&gt; d.Name)</c> on any value object of one value.
/// </summary>
/// <remarks>
///     Reported inside a query lambda only, where both read the same column the same way: a <c>Text</c>'s own search is
///     its value's <c>LIKE</c>, and a value object of one value orders by its column.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ValueInQueryAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK301";

    private const string Text = "Rask.Values.Text";

    private const string Value = "Value";

    /// <summary>A query reads .Value where the value object says it: '{0}' reads the value object's .Value, which the query needs no more: '{1}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    /// }
    ///
    /// public static class Search
    /// {
    ///     public static async Task Run(string typed)
    ///     {
    ///         var found = await Product.Where(p => p.Name.Value.Contains(typed));   // RASK301
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    /// }
    ///
    /// public static class Search
    /// {
    ///     public static async Task Run(string typed)
    ///     {
    ///         var found = await Product.Where(p => p.Name.Contains(typed));
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask301 = new(
        Id,
        "A query reads .Value where the value object says it",
        "'{0}' reads the value object's .Value, which the query needs no more: '{1}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A Text searches by itself in a query — d.Name.Contains(typed), StartsWith, EndsWith, the column's LIKE — and "
                     + "a value object of one value orders by itself — OrderBy(d => d.Name). The .Value between says nothing more.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask301);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Text) is { } text)
            {
                start.RegisterSyntaxNodeAction(c => Analyze(c, text), SyntaxKind.SimpleMemberAccessExpression);
            }
        });
    }

    // Every `x.Y.Value`: searched on, or ordered by.
    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol text)
    {
        var value = (MemberAccessExpressionSyntax)context.Node;
        if (!string.Equals(value.Name.Identifier.ValueText, Value, StringComparison.Ordinal) ||
            context.SemanticModel.GetSymbolInfo(value, context.CancellationToken).Symbol is not IPropertySymbol held ||
            held.ContainingType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return;
        }

        if ((Searched(value, held, text, context.SemanticModel, context.CancellationToken) ?? Ordered(value, context.SemanticModel, context.CancellationToken))
                is not ({ } written, { } replacement) ||
            !ReferenceComparisonAnalyzer.InQuery(value, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty.Add(ReadByIdAnalyzer.ReplacementProperty, replacement);
        context.ReportDiagnostic(Diagnostic.Create(Rask301, written.GetLocation(), properties, written.ToString(), replacement));
    }

    // `d.Name.Value.Contains(typed)` on a Text: the call, and the same call on the text.
    private static (ExpressionSyntax, string)? Searched(
        MemberAccessExpressionSyntax value, IPropertySymbol held, INamedTypeSymbol text, SemanticModel model, CancellationToken cancellationToken) =>
        SymbolEqualityComparer.Default.Equals(held.ContainingType, text) &&
        value.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Contains" or "StartsWith" or "EndsWith" } search &&
        search.Expression == value &&
        search.Parent is InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments } call &&
        arguments[0] is { NameColon: null, RefKindKeyword.RawKind: 0 } argument &&
        model.GetTypeInfo(argument.Expression, cancellationToken).Type?.SpecialType == SpecialType.System_String
            ? (call, value.Expression.WithoutTrivia() + "." + search.Name.Identifier.ValueText + "(" + argument.WithoutTrivia() + ")")
            : null;

    // `OrderBy(d => d.Name.Value)` (ThenBy, the descending ones) on a value object of one value: the body, without .Value.
    private static (ExpressionSyntax, string)? Ordered(MemberAccessExpressionSyntax value, SemanticModel model, CancellationToken cancellationToken)
    {
        if (value.Parent is not LambdaExpressionSyntax { Parent: ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax order } } } lambda ||
            lambda.ExpressionBody != value ||
            order.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" } ||
            model.GetTypeInfo(value.Expression, cancellationToken).Type is not { } holder ||
            AggregateShape.ValueObjectTypeOf(holder) is not { } valueObject ||
            !AggregateShape.HoldsOneValue(valueObject))
        {
            return null;
        }

        return (value, value.Expression.WithoutTrivia().ToString());
    }
}
