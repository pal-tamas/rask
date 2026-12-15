using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK364 — <c>Ui.MenuItem….SignOut()</c>, a step Rask no longer has.
///     <para>
///         It named a menu item "Sign out" with the arrow icon, and asked "Are you sure you want to sign out?" before
///         following a link to a sign-out page or endpoint. Signing out is one press now, with no question: the item runs
///         <c>User.SignOut()</c> itself. The name binds to nothing (CS1061) without saying so; this says so, and the
///         quick-fix writes the item.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredMenuItemSignOutAnalyzer : DiagnosticAnalyzer
{
    private const string MenuItemFullName = "Rask.UiMenuItem";

    private static readonly DiagnosticDescriptor Rask364 = new(
        "RASK364",
        "A menu item's .SignOut() is retired: the item runs User.SignOut()",
        "'.SignOut()' on a menu item is retired: write the item that signs out in one press — "
        + "Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).OnClick(() => User.SignOut())[\"Kijelentkezés\"]",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Ui.MenuItem's .SignOut() step named the row from the catalog and asked before a link to a sign-out "
                     + "page was followed. A sign-out is one press with no question, and no page: the menu item runs "
                     + "User.SignOut(), which ends the session and lands on the sign-in page.",
        helpLinkUri: DiagnosticHelp.Link("RASK364"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask364);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(MenuItemFullName) is not { } menuItem)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(ctx => Analyze(ctx, menuItem), SyntaxKind.InvocationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol menuItem)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SignOut" } access
            || invocation.ArgumentList.Arguments.Count != 0
            || context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not null
            || !SymbolEqualityComparer.Default.Equals(
                context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type, menuItem))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask364, invocation.GetLocation()));
    }
}
