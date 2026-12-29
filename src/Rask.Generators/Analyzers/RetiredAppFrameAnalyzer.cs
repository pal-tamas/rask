using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK362 — <c>Ui.AppFrame</c>, which Rask no longer has.
///     <para>
///         The frame was the kit's own, not Flux's, and is retired: an app lays its frame out of Flux's parts, as Flux's
///         sidebar layout does — <c>Ui.Sidebar</c> with its brand, <c>Ui.SidebarNav</c> and a <c>Ui.SidebarProfile</c> menu
///         whose item signs out (<c>User.SignOut()</c>), <c>Ui.Header</c> with the page's own <c>Ui.Breadcrumbs</c>, and
///         <c>Ui.Main</c>. The name binds to nothing (CS0117) without saying what replaced it; this says so, beside it.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredAppFrameAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rask362 = new(
        "RASK362",
        "Ui.AppFrame is retired: lay the frame out of Flux's sidebar layout",
        "'Ui.AppFrame' is retired: lay the frame out of Flux's parts — Ui.Sidebar (Ui.SidebarBrand, Ui.SidebarNav, a "
        + "Ui.Dropdown with Ui.SidebarProfile and a Ui.MenuItem.OnClick(() => User.SignOut())), Ui.Header (Ui.SidebarToggle, "
        + "the page's Ui.Breadcrumbs) and Ui.Main, with Ui.Toast and Ui.Confirm placed once — the recipe is "
        + DocsSite.Guides + "ui-kit/#an-apps-layout",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Ui.AppFrame drew an app's frame in one line, with breadcrumbs written from its menu and a sign-out "
                     + "that asked first. It was not one of Flux UI's components and is gone: the layout is Flux's sidebar "
                     + "layout written out of the kit's Flux parts, breadcrumbs are the page's own, as in Flux, and signing "
                     + "out is an ordinary menu item running User.SignOut(), one press.",
        helpLinkUri: DiagnosticHelp.Link("RASK362"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask362);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (!string.Equals(access.Name.Identifier.ValueText, "AppFrame", StringComparison.Ordinal)
            || context.SemanticModel.GetSymbolInfo(access, context.CancellationToken).Symbol is not null
            || context.SemanticModel.GetSymbolInfo(access.Expression, context.CancellationToken).Symbol is not INamedTypeSymbol
            {
                Name: "Ui", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true },
            })
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask362, access.GetLocation()));
    }
}
