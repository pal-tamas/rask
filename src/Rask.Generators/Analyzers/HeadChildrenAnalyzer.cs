using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK019 — flags <c>Head()[...]</c> child indexing.
///     <para>
///         The framework treats <c>&lt;head&gt;</c> as a managed slot — content goes in
///         via the <c>Component? Head</c> override on any component in the tree, and the
///         scoped-css link / scoped-js script tags are auto-emitted. Passing children to
///         the <c>Head</c> element bypasses that pipeline and produces a head that the
///         framework can't dedupe or splice into. We forbid the pattern at compile time.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HeadChildrenAnalyzer : DiagnosticAnalyzer
{
    private const string HeadFullName = "Rask.Core.HTMLHeadElement";
    private const string RaskCoreAssembly = "Rask.Core";

    /// <summary>RASK019: &lt;head&gt; is a framework-managed slot — declare contents via Component.HeadAssets.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class OrdersPage : Component
    /// {
    ///     protected override Component? Render() => Head[Title["Orders"]];   // RASK019
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class OrdersPage : Component
    /// {
    ///     protected override Component? HeadAssets => Title["Orders"];
    ///
    ///     protected override Component? Render() => P["Orders"];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask019 = new(
        "RASK019",
        "<head> is a framework-managed slot — declare contents via Component.HeadAssets",
        "Do not pass children to '<head>'; declare head content by overriding the 'protected Component? HeadAssets' property on any component instead. The framework collects, dedupes, and splices contributions automatically.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Rask owns <head>: it collects each component's 'Head' contribution, dedupes it, and splices the "
                     + "result in, so the element itself takes no children. Contribute by overriding 'protected override "
                     + "Component? Head => …' on any component in the tree — that is what makes a page's title and meta "
                     + "composable with the shell's.",
        helpLinkUri: DiagnosticHelp.Link("RASK019"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask019);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Rask.Core has internal call sites (e.g. RootErrorBoundary's fallback
            // page) that legitimately fill <head> in-line — those framework-managed
            // surfaces aren't user-facing. Mirrors RASK014's skip pattern.
            if (string.Equals(start.Compilation.AssemblyName, RaskCoreAssembly, StringComparison.Ordinal))
            {
                return;
            }

            var headType = start.Compilation.GetTypeByMetadataName(HeadFullName);
            if (headType is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, headType),
                SyntaxKind.ElementAccessExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol headType)
    {
        var node = (ElementAccessExpressionSyntax)context.Node;
        // `Head[...]` — the indexer's receiver is the head component itself.
        var receiverType = (ModelExtensions
            .GetTypeInfo(context.SemanticModel, node.Expression, context.CancellationToken).Type);
        if (receiverType is null)
        {
            return;
        }

        if (!SymbolEqualityComparer.Default.Equals(receiverType, headType))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask019, node.ArgumentList.GetLocation()));
    }
}
