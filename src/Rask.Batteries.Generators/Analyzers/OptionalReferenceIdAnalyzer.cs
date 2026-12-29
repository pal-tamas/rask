using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK326 — <c>f.Vehicle.Id</c> on an optional reference (<c>BelongsTo&lt;Vehicle&gt;?</c>) nothing proves is set: the typed
///     <c>Id</c> of a reference throws when there is none. <c>f.Vehicle?.Id</c> is the id, or null for none.
/// </summary>
/// <remarks>
///     "Proves" is the compiler's own nullable flow analysis: a read inside an <c>is not null</c> / <c>!= null</c> branch, after
///     a <c>!</c> or a pattern has the reference known to be set and is not reported. Only a reference the analysis says may
///     be null is — so a project with nullable annotations off reports nothing.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OptionalReferenceIdAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK326";

    /// <summary>The Id of an optional reference is read without proof it is set: '{0}' throws when the reference is not set — read '{1}', which is null for none.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Product>? Product { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static ProductId Id(Order order) => order.Product.Id;   // RASK326
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId> { }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public BelongsTo<Product>? Product { get; private set; }
    /// }
    ///
    /// public static class Reads
    /// {
    ///     public static ProductId? Id(Order order) => order.Product?.Id;
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask326 = new(
        Id,
        "The Id of an optional reference is read without proof it is set",
        "'{0}' throws when the reference is not set — read '{1}', which is null for none",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The typed Id of an optional BelongsTo<X>? throws when the reference is not set. Read it as vehicle?.Id, "
                     + "which is null for none, or prove it set first: an 'is not null' branch, a '!' or a pattern.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask326);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(BelongsToShape.MetadataName) is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (access.Name is not IdentifierNameSyntax { Identifier.ValueText: "Id" } name ||
            context.SemanticModel.GetSymbolInfo(access, context.CancellationToken).Symbol is not IPropertySymbol)
        {
            return;
        }

        var held = context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken);
        if (held.Type is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } optional ||
            BelongsToShape.TargetOf(optional) is null ||
            held.Nullability.FlowState != NullableFlowState.MaybeNull)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask326, name.GetLocation(), access.ToString(), access.Expression.ToString() + "?.Id"));
    }
}
