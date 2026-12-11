using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Generators.Analyzers;

/// <summary>
///     Reports an aggregate's editor, <c>Driver.Editor(…)</c>, drawn outside a <c>[Route]</c> page's own code.
/// </summary>
/// <remarks>
///     The editor opens at <c>/drivers/new</c> and <c>/drivers/{id}/edit</c>, which the routes generator registers for the
///     page whose own declaration calls <c>X.Editor(…)</c> — it reads the page's syntax, not what the page draws. Called
///     in a component the page renders, the page gets no such addresses: the links to it would 404 and the editor would
///     never open, which the editor itself only finds out at run time. The call site says it all, so the build says it.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EditorOutsideItsPageAnalyzer : DiagnosticAnalyzer
{
    private const string RouteAttribute = "Rask.Core.Routing.RouteAttribute";

    private static readonly DiagnosticDescriptor Rask266 = new(
        "RASK266",
        "An aggregate's editor drawn outside its list page's own code",
        "'{0}.Editor(…)' is called in '{1}', which is no [Route] page, so no page answers its /new and /{{id}}/edit — call "
        + "it in the list page's own code",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "An aggregate's editor opens at the list's /new and /{id}/edit addresses. The routes generator "
                     + "registers them for the [Route] page whose own declaration calls X.Editor(…); a call in another "
                     + "component, even one that page draws, registers nothing, so the editor never opens. Move the "
                     + "call into the list page's Render (or a member of the page).",
        helpLinkUri: DiagnosticHelp.Link("RASK266"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask266);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!method.IsStatic
            || !string.Equals(method.Name, "Editor", StringComparison.Ordinal)
            || method.ReturnType is not INamedTypeSymbol { Name: "UiAggregateEditor", Arity: 3 } returned
            || !string.Equals(returned.ContainingNamespace?.ToDisplayString(), "Rask", StringComparison.Ordinal))
        {
            return;
        }

        // As the routes generator reads it: the type whose declaration holds the call.
        var declaration = invocation.Syntax.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        if (declaration is null
            || invocation.SemanticModel?.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol holder)
        {
            return;
        }

        if (holder.GetAttributes().Any(static a => string.Equals(a.AttributeClass?.ToDisplayString(), RouteAttribute, StringComparison.Ordinal)))
        {
            return;
        }

        var aggregate = returned.TypeArguments[0].Name;
        context.ReportDiagnostic(Diagnostic.Create(Rask266, invocation.Syntax.GetLocation(), aggregate, holder.Name));
    }
}
