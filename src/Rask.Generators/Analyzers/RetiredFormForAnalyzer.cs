using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

// RASK337 — `Form.For(Driver.Change, id)[f => …]` is retired: a form that writes is a plain form over the component's own
// members, its submit the visible call of the entry — `Ui.Form.OnSubmit(() => Driver.Change(Id, Name!))[Ui.Field.Bind(() => Name)]`.
// The compiler alone would say "'RaskSeed_Form' does not contain a definition for 'For'"; this says what replaced it, at
// the same span, and carries the quick-fix that rewrites it (Fix all over the solution).
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredFormForAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK337";

    private static readonly DiagnosticDescriptor Rask337 = new(
        Id,
        "Form.For is retired",
        "Form.For({0}) is retired — write a plain form: the fields as the component's own members and the submit as the entry's call, Ui.Form.OnSubmit(() => {0}(…))[Ui.Field.Bind(() => …)]",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A form over an operation is now a plain form: its fields are the component's own members, filled in OnMount for an "
        + "edit, and its submit calls the entry. The quick-fix rewrites it, Fix all over the solution.",
        DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask337);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(static c =>
        {
            var call = (InvocationExpressionSyntax)c.Node;
            if (IsFormFor(call, c.SemanticModel, c.CancellationToken))
            {
                var operation = call.ArgumentList.Arguments.Count > 0 ? call.ArgumentList.Arguments[0].Expression.ToString() : "…";
                c.ReportDiagnostic(Diagnostic.Create(Rask337, call.GetLocation(), operation));
            }
        }, SyntaxKind.InvocationExpression);
    }

    // `Form.For(…)` where `Form` is Rask's form seed, or a bare `Form` that binds to nothing (an app whose components no
    // longer get the entry): the name and the receiver's type, since `For` itself binds to nothing now.
    internal static bool IsFormFor(InvocationExpressionSyntax call, SemanticModel model, System.Threading.CancellationToken cancellationToken) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "For" } access
        && model.GetTypeInfo(access.Expression, cancellationToken).Type switch
        {
            INamedTypeSymbol { Name: "RaskSeed_Form", ContainingNamespace: { Name: "Core", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } } => true,
            null or IErrorTypeSymbol => access.Expression is IdentifierNameSyntax { Identifier.ValueText: "Form" },
            _ => false,
        };
}
