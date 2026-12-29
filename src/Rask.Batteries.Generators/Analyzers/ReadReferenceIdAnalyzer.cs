using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK308 — <c>t.Provider == default</c>: the generated comparison with the default id names a row, never "none".
///     RASK300 — a query compares a read face's foreign-key column with an id where its navigation says the same:
///     <c>Transaction.Where(t =&gt; t.ProviderId == id)</c> is <c>t.Provider == id</c>, the aggregate's own word.
/// </summary>
/// <remarks>
///     Reported inside a query lambda, where the face has a navigation named as the column without its <c>Id</c> whose
///     face compares with the id compared here (the generated <c>==</c> of a face keyed by a value-type id). The query reads
///     the navigation's comparison as the same column, so nothing changes in SQL; the quick-fix writes the navigation.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReadReferenceIdAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK300";

    private const string ReadModel = "Rask.Data.IReadModel";

    private const string IdSuffix = "Id";

    /// <summary>A read face's id column compared where its navigation says the same: '{0}' compares the column of the reference '{1}', which says it by its own name: '{2}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer> Customer { get; private set; }
    /// }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task Of(CustomerId id)
    ///     {
    ///         var orders = await Order.Where(o => o.CustomerId == id);   // RASK300
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer> Customer { get; private set; }
    /// }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task Of(CustomerId id)
    ///     {
    ///         var orders = await Order.Where(o => o.Customer == id);
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask300 = new(
        Id,
        "A read face's id column compared where its navigation says the same",
        "'{0}' compares the column of the reference '{1}', which says it by its own name: '{2}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A read face compares a navigation with an id — Transaction.Where(t => t.Provider == id) — as the reference's "
                     + "column, the same word the aggregate's BelongsTo is compared by. t.ProviderId == id reads the same "
                     + "column under a second name.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <summary>RASK308: A read face's navigation compared with the default id.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Customer : Aggregate<CustomerId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Customer>? Customer { get; private set; }
    /// }
    ///
    /// public static class Lookup
    /// {
    ///     public static async Task Guests()
    ///     {
    ///         var orders = await Order.Where(o => o.Customer == default);   // RASK308
    ///     }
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
    /// public static class Lookup
    /// {
    ///     public static async Task Guests()
    ///     {
    ///         var orders = await Order.Where(o => o.Customer == null);
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask308 = new(
        "RASK308",
        "A read face's navigation compared with the default id",
        "'{0}' compares the navigation with the default id, which names no row — compare with null for no row: '{1}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A read face's navigation compares with an id as the row that id names: t.Provider == default is the row "
                     + "whose id is the default, never the absence of one. 'No row' is t.Provider == null.",
        helpLinkUri: DiagnosticHelp.Link("RASK308"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask300, Rask308);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(ReadModel) is { } readModel)
            {
                start.RegisterSyntaxNodeAction(c => Analyze(c, readModel), SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol readModel)
    {
        var comparison = (BinaryExpressionSyntax)context.Node;
        if (DefaultId(comparison, context.SemanticModel, readModel, context.CancellationToken) is { } nothing)
        {
            var none = ImmutableDictionary<string, string?>.Empty.Add(ReadByIdAnalyzer.ReplacementProperty, "null");
            var written = comparison.ReplaceNode(nothing, SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression).WithTriviaFrom(nothing));
            context.ReportDiagnostic(Diagnostic.Create(Rask308, nothing.GetLocation(), none, comparison.ToString(), written.ToString()));
            return;
        }

        var (column, id) = comparison.Left is MemberAccessExpressionSyntax ? (comparison.Left, comparison.Right) : (comparison.Right, comparison.Left);
        if (column is not MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression } access ||
            Navigation(access, id, context.SemanticModel, readModel, context.CancellationToken) is not { } navigation ||
            !ReferenceComparisonAnalyzer.InQuery(comparison, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        var replacement = access.Expression.WithoutTrivia() + "." + navigation;
        var properties = ImmutableDictionary<string, string?>.Empty.Add(ReadByIdAnalyzer.ReplacementProperty, replacement);
        context.ReportDiagnostic(Diagnostic.Create(Rask300, access.GetLocation(), properties, comparison.ToString(), navigation, replacement));
    }

    // `t.Provider == default`, `default(ProviderId) != t.Provider`: the default operand of the face's generated id comparison.
    private static ExpressionSyntax? DefaultId(
        BinaryExpressionSyntax comparison, SemanticModel model, INamedTypeSymbol readModel, CancellationToken cancellationToken)
    {
        var nothing = IsDefault(comparison.Left) ? comparison.Left : null;
        if (IsDefault(comparison.Right))
        {
            nothing = comparison.Right;
        }

        return nothing is not null &&
               model.GetSymbolInfo(comparison, cancellationToken).Symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator, ContainingType: { } face } &&
               face.AllInterfaces.Contains(readModel, SymbolEqualityComparer.Default)
            ? nothing
            : null;
    }

    private static bool IsDefault(ExpressionSyntax side) =>
        side.IsKind(SyntaxKind.DefaultLiteralExpression) || side is DefaultExpressionSyntax;

    // The navigation `access` is the column of — `Provider` for `t.ProviderId` — when it compares with the id compared here.
    private static string? Navigation(
        MemberAccessExpressionSyntax access, ExpressionSyntax id, SemanticModel model, INamedTypeSymbol readModel, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(access, cancellationToken).Symbol is not IPropertySymbol { Name: var name, ContainingType: { } face } ||
            name.Length <= IdSuffix.Length || !name.EndsWith(IdSuffix, StringComparison.Ordinal) ||
            !face.AllInterfaces.Contains(readModel, SymbolEqualityComparer.Default) ||
            model.GetTypeInfo(id, cancellationToken).Type is not { } compared)
        {
            return null;
        }

        var navigation = name.Substring(0, name.Length - IdSuffix.Length);
        return face.GetMembers(navigation).OfType<IPropertySymbol>().FirstOrDefault() is { Type: INamedTypeSymbol target } &&
               target.AllInterfaces.Contains(readModel, SymbolEqualityComparer.Default) &&
               target.GetMembers("op_Equality").OfType<IMethodSymbol>().Any(o =>
                   o.Parameters.Length == 2 && SymbolEqualityComparer.Default.Equals(o.Parameters[1].Type, compared))
            ? navigation
            : null;
    }
}
