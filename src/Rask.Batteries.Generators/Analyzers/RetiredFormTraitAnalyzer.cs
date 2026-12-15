using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK207 — an aggregate says <c>IHasForm</c>, <c>IHasCreateForm</c> or <c>IHasUpdateForm</c>, the traits that made a
///     form model of every property it stores. A form is made from an entry's parameters now —
///     <c>Form.For(X.Create)</c>, <c>Form.For(X.Update, id)</c> — and an aggregate that writes no Create or Update gets one
///     generated from what it stores, so the trait says nothing.
/// </summary>
/// <remarks>
///     The quick-fix takes the trait off; for <c>IHasForm</c> and <c>IHasUpdateForm</c> it says <c>IUpdatable</c> in its
///     place, so the edit stays (Fix all).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredFormTraitAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK207";

    /// <summary>The trait the diagnostic names, for the quick-fix.</summary>
    public const string TraitProperty = "Trait";

    private static readonly string[] Traits = ["IHasForm", "IHasCreateForm", "IHasUpdateForm"];

    private static readonly DiagnosticDescriptor Rask204 = new(
        Id,
        "A form trait that makes nothing any more",
        "'{0}' says '{1}', which no longer makes a form model — a form is made from an entry: Form.For({0}.Create), "
        + "Form.For({0}.Update, id), and {0} gets a Create{2} generated from what it stores where it writes none; take "
        + "'{1}' off{3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "IHasForm, IHasCreateForm and IHasUpdateForm generated a form model of every property an aggregate "
                     + "stores (XModel, X.Create(model), X.Update(id, model), X.Model(id), ToModel()). A form's fields are "
                     + "an entry's parameters now, and its layout is markup the page writes: Form.For(X.Create) and "
                     + "Form.For(X.Update, id). An aggregate that writes no Create, or says IUpdatable and writes no "
                     + "Update, gets one generated from its stored properties.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask204);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Only where Rask.Data is referenced: an app of its own may well name an IHasForm of its own.
            if (RetiredMarkerName.ReferencesRaskData(start.Compilation))
            {
                start.RegisterSyntaxNodeAction(Analyze, Microsoft.CodeAnalysis.CSharp.SyntaxKind.SimpleBaseType);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        // The traits are gone from Rask.Data, so the name binds to nothing: it is matched as written.
        var baseType = (SimpleBaseTypeSyntax)context.Node;
        if (RetiredMarkerName.Of(baseType.Type) is not { } name ||
            !Traits.Contains(name, StringComparer.Ordinal) ||
            baseType.Parent?.Parent is not TypeDeclarationSyntax declaration ||
            !RetiredMarkerName.IsRetired(context.SemanticModel, baseType.Type, context.Compilation, context.CancellationToken))
        {
            return;
        }

        var edits = !string.Equals(name, "IHasCreateForm", StringComparison.Ordinal);
        context.ReportDiagnostic(Diagnostic.Create(
            Rask204,
            baseType.GetLocation(),
            ImmutableDictionary<string, string?>.Empty.Add(TraitProperty, name),
            declaration.Identifier.ValueText,
            name,
            edits ? " and Update" : "",
            edits ? " and say 'IUpdatable'" : ""));
    }
}
