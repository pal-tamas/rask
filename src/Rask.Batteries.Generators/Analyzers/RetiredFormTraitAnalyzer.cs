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
///     form model of every property it stores. A form is over an entry's request now —
///     <c>Ui.Form.Model(Model).OnSubmit(r =&gt; X.Create(r))</c> over an <c>X.CreateRequest</c> — which every partial aggregate
///     gets, so the trait says nothing.
/// </summary>
/// <remarks>
///     The quick-fix takes the trait off (Fix all).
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
        "'{0}' says '{1}', which no longer makes a form model — a form is over an entry's request: {0}.CreateRequest, "
        + "{0}.UpdateRequest, which a partial {0} gets{2}; take '{1}' off",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "IHasForm, IHasCreateForm and IHasUpdateForm generated a form model of every property an aggregate "
                     + "stores (XModel, X.Create(model), X.Update(id, model), X.Model(id), ToModel()). A form is over an entry's "
                     + "request now, and its layout is markup the page writes: Ui.Form.Model(Model).OnSubmit(r => X.Create(r)). "
                     + "Every partial aggregate gets X.CreateRequest and X.UpdateRequest from its stored properties; its edit "
                     + "is its own public Update(…).",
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
            edits ? ", and its edit is a public 'Update(…)' of its own" : ""));
    }
}
