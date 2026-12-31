using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK390 — a <c>Money</c> is bound where one input of the browser's would have to hold it, or a <c>DateRange</c> to an input:
///     <c>Ui.Field.Bind(() =&gt; r.Price)</c> with no control inside, <c>Ui.Input.Bind(() =&gt; r.Stay)</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MemberWithoutInputAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK390: A member of two parts is bound to one input.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// Ui.Field.Bind(() => r.Price)   // RASK390: a Money is an amount and a currency
    /// Ui.Input.Bind(() => r.Stay)    // RASK390: a DateRange is two days
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Ui.Field.Bind(() => r.Price)[MoneyField.Bind(() => r.Price)]    // a control of the app's own: an IFormControl<Money>
    /// Ui.Field.Bind(() => r.Stay)    // a calendar of two months, with the usual periods
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask390 = new(
        "RASK390",
        "A member of two parts is bound to one input",
        "{0} is {1}, which no one input holds: write {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A field draws the browser's own input for its member's type, and the browser has none for an amount with its currency, and no one input holds two days. "
        + "What stands there is the page's to say: a control of the app's own for the money, and for the days a field, which draws a calendar of two months.",
        DiagnosticHelp.Link("RASK390"));

    private const string Field = "Rask.UiBoundField`1";
    private const string Inputs = "Rask.UiBoundTextInput`1";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask390);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Field) is not { } field)
            {
                return;
            }

            var inputs = start.Compilation.GetTypeByMetadataName(Inputs);
            start.RegisterSyntaxNodeAction(ctx => Analyze(ctx, field, inputs), SyntaxKind.InvocationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol field, INamedTypeSymbol? inputs)
    {
        var bind = (InvocationExpressionSyntax)context.Node;
        if (bind.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Bind" } step
            || context.SemanticModel.GetTypeInfo(bind, context.CancellationToken).Type is not INamedTypeSymbol { IsGenericType: true } control
            || Said(control.TypeArguments[0], bind.ArgumentList) is not { } said)
        {
            return;
        }

        var isField = SymbolEqualityComparer.Default.Equals(control.OriginalDefinition, field);

        // A field draws the days of a range itself, a calendar of two months with the usual periods: only an input is refused them.
        if (isField && string.Equals(said.What, "two days", StringComparison.Ordinal))
        {
            return;
        }

        if (isField ? KitChain.HoldsControl(KitChain.Rest(bind).Children) : !SymbolEqualityComparer.Default.Equals(control.BaseType?.OriginalDefinition, inputs))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask390, step.Name.GetLocation(), KitChain.Member(bind) ?? control.TypeArguments[0].Name, said.What, isField ? said.Write + " after it" : $"Ui.Field.Bind(…){said.Write}"));
    }

    // What the member is, and what stands in its field.
    private static (string What, string Write)? Said(ITypeSymbol type, ArgumentListSyntax member)
    {
        for (var at = type; at is not null; at = at.BaseType)
        {
            if (at.ContainingNamespace is { Name: "Values", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } })
            {
                switch (at.Name)
                {
                    case "Money":
                        return ("an amount and a currency", $"[MoneyField.Bind{member}], a control of your own that is an IFormControl<Money>,");
                    case "DateRange":
                        return ("two days", "[Ui.Calendar.NumberOfMonths(2)]");
                }
            }
        }

        return null;
    }
}
