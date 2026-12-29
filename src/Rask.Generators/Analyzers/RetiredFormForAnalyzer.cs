using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK337 — <c>Form.For(Driver.Update, id)[f =&gt; …]</c> or <c>Driver.Editor(…)[f =&gt; …]</c>, which are retired: a form is
///     over its entry's request, and its submit is the visible call that hands it over.
/// </summary>
/// <remarks>
///     Neither binds to anything now, so the compiler alone would say that <c>For</c> or <c>Editor</c> does not exist; this says
///     what is written in their place. The quick-fix rewrites a <c>Form.For</c>; an editor's two pages are the page's to write.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredFormForAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK337";

    private static readonly DiagnosticDescriptor Rask337 = new(
        Id,
        "A form is over its entry's request",
        "'{0}' is retired — {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Form.For(X.Create) and Form.For(X.Update, id) hid the request they saved, and X.Editor(…) hid the two "
                     + "pages it opened. A form is written over the request now, and hands it to the entry itself: "
                     + "Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => …] over an X.CreateRequest the page holds, or over a "
                     + "Query of X.UpdateRequest.Of(Id) for a stored one. A form that opens over a list is a page of its own: "
                     + "[Route(\"/drivers/create\"), Over<DriversPage>].",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask337);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (RetiredForm.Of(call, context.SemanticModel, context.CancellationToken) is { } form)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask337, call.GetLocation(), "Form.For(" + form.Step + ")", Written(form)));
        }
        else if (EditorOf(call, context.SemanticModel, context.CancellationToken) is { } aggregate)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask337, call.GetLocation(), aggregate.Name + ".Editor(…)",
                "write its two forms as pages over the list, [Route(\"…/create\"), Over<…Page>] and [Route(\"…/{Id}/update\"), Over<…Page>], each "
                + "'Ui.Dialog[Ui.Form.Model(Model).OnSubmit(r => " + aggregate.Name + ".Update(Id, r))[r => …]]'"));
        }
    }

    // What stands in the form's place, or why it cannot yet.
    private static string Written(RetiredForm form)
    {
        if (form.Aggregate is not { } aggregate)
        {
            return "write 'Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => …]' over the entry's request";
        }

        if (form.Request is not { } request)
        {
            return aggregate.Name + " has no request for it: declare '" + aggregate.Name + "' partial, and give the entry parameters a form's fields hold";
        }

        var named = aggregate.Name + "." + request.Name;
        return form.Id is null
            ? "write 'Ui.Form.Model(Model).OnSubmit(r => " + form.Step + "(r))[r => …]' over a '" + named + " Model' the page holds"
            : "write 'Ui.Form.Model(Model).OnSubmit(r => " + form.Step + "(" + form.Id + ", r))[r => …]' over a 'Query<" + named + "> Model => Query(() => "
              + named + ".Of(" + form.Id + "))'";
    }

    // `Driver.Editor(…)` that binds to nothing, on an aggregate.
    private static INamedTypeSymbol? EditorOf(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Editor" } access &&
        model.GetSymbolInfo(access.Expression, cancellationToken).Symbol is INamedTypeSymbol aggregate && AggregateShape.IsAggregate(aggregate) &&
        model.GetSymbolInfo(call, cancellationToken) is { Symbol: null, CandidateSymbols.IsEmpty: true }
            ? aggregate
            : null;
}
