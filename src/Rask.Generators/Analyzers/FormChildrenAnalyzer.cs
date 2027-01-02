using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK385 — a form whose content is a function of its model is given plain children:
///     <c>Ui.Form.Model(m)[a, b]</c>, <c>Form.Model(query)[a, b]</c>.
///     <para>
///         The indexers every component inherits take them, and the form, which draws what <c>[r =&gt; […]]</c> returns, drew
///         nothing. Core's <c>Form.Model(m)[a, b]</c> over a model the page holds is a <c>&lt;form&gt;</c> with children, and
///         no business of this rule.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FormChildrenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK385: A form is given children it does not draw.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Signup
    /// {
    ///     public string? Name { get; set; }
    /// }
    ///
    /// public sealed partial class SignupPage : Component
    /// {
    ///     private Query<Signup> Model => Query(() => Task.FromResult(new Signup()));
    ///
    ///     protected override Component? Render() =>
    ///         Form.Model(Model)[Ui.Field.Bind(() => Model.Data!.Name)];   // RASK385
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Signup
    /// {
    ///     public string? Name { get; set; }
    /// }
    ///
    /// public sealed partial class SignupPage : Component
    /// {
    ///     private Query<Signup> Model => Query(() => Task.FromResult(new Signup()));
    ///
    ///     protected override Component? Render() =>
    ///         Form.Model(Model)[r => [Ui.Field.Bind(() => r.Name)]];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask385 = new(
        "RASK385",
        "A form is given children it does not draw",
        "This form draws only what its content function returns: write [r => [ … ]] and bind the fields to r",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "Ui.Form, and a form over a query, hand their content the object they edit. Children written straight into the "
        + "brackets are never drawn, and over a query they could name no working copy to be bound to.",
        DiagnosticHelp.Link("RASK385"));

    /// <summary>RASK387: A form's content reads the submit off its model.</summary>
    /// <remarks>
    ///     Reported for a model that has a <c>Submitting</c> or an <c>Error</c> of its own too, since nothing tells the two apart: with both
    ///     parameters written, <c>r.Error</c> is the model's.
    /// </remarks>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Signup
    /// {
    ///     public string? Name { get; set; }
    ///     public bool Submitting { get; set; }
    /// }
    ///
    /// public sealed partial class SignupPage : Component
    /// {
    ///     private Query<Signup> Model => Query(() => Task.FromResult(new Signup()));
    ///
    ///     protected override Component? Render() =>
    ///         Form.Model(Model)[r => [Input.Bind(() => r.Name), Button.Disabled(r.Submitting)["Save"]]];   // RASK387
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Signup
    /// {
    ///     public string? Name { get; set; }
    /// }
    ///
    /// public sealed partial class SignupPage : Component
    /// {
    ///     private Query<Signup> Model => Query(() => Task.FromResult(new Signup()));
    ///
    ///     protected override Component? Render() =>
    ///         Form.Model(Model)[(r, submit) => [Input.Bind(() => r.Name), Button.Disabled(submit.Submitting)["Save"]]];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask387 = new(
        "RASK387",
        "A form's content reads the submit off its model",
        "'{0}' is the form's model, and .{1} is what its submit is doing: write [({0}, submit) => [ … ]] and read submit.{1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A form hands its content the model first and the state of the submit second. Written with both parameters, "
        + "a member of the model's own by that name is read off the first.",
        DiagnosticHelp.Link("RASK387"));

    private static readonly ImmutableArray<string> SubmitForms = ["Rask.Core.HTMLFormElement`1", "Rask.Core.Forms.QueryForm`1"];

    private static readonly ImmutableArray<string> Forms = ["Rask.Old.UiForm`1", "Rask.Core.Forms.QueryForm`1"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask385, Rask387);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            var forms = Forms.Select(start.Compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>().ToImmutableArray();
            if (!forms.IsEmpty)
            {
                start.RegisterOperationAction(ctx => Analyze(ctx, forms), OperationKind.PropertyReference);
            }

            var submits = SubmitForms.Select(start.Compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>().ToImmutableArray();
            if (!submits.IsEmpty)
            {
                // The syntax, since a model with no such member leaves the lambda unbound.
                start.RegisterSyntaxNodeAction(ctx => AnalyzeSubmit(ctx, submits), SyntaxKind.ElementAccessExpression);
            }
        });
    }

    // The form's own indexer takes the function; one it inherits takes children.
    private static void Analyze(OperationAnalysisContext context, ImmutableArray<INamedTypeSymbol> forms)
    {
        var read = (IPropertyReferenceOperation)context.Operation;
        if (read.Property.IsIndexer
            && read.Syntax is ElementAccessExpressionSyntax { ArgumentList: var children }
            && read.Instance?.Type?.OriginalDefinition is INamedTypeSymbol form
            && forms.Contains(form, SymbolEqualityComparer.Default)
            && !SymbolEqualityComparer.Default.Equals(read.Property.ContainingType.OriginalDefinition, form))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask385, children.GetLocation()));
        }
    }

    private static void AnalyzeSubmit(SyntaxNodeAnalysisContext context, ImmutableArray<INamedTypeSymbol> forms)
    {
        var access = (ElementAccessExpressionSyntax)context.Node;
        if (access.ArgumentList.Arguments.Count != 1
            || access.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax content
            || OnlyParameter(content) is not { } model
            || context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type?.OriginalDefinition is not INamedTypeSymbol form
            || !forms.Contains(form, SymbolEqualityComparer.Default))
        {
            return;
        }

        foreach (var read in content.Body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>())
        {
            if (read.Name.Identifier.ValueText is "Submitting" or "Error"
                && read.Expression is IdentifierNameSyntax name
                && context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is IParameterSymbol parameter
                && parameter.DeclaringSyntaxReferences.Any(declared => declared.Span == model.Span)
                && !BindsIt(read))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rask387, read.GetLocation(), model.Identifier.ValueText, read.Name.Identifier.ValueText));
            }
        }
    }

    private static ParameterSyntax? OnlyParameter(LambdaExpressionSyntax content) => content switch
    {
        SimpleLambdaExpressionSyntax { Parameter: var one } => one,
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: { Count: 1 } several } => several[0],
        _ => null,
    };

    // `.Bind(() => r.Error)`: a member is bound, which no state of a submit can be.
    private static bool BindsIt(MemberAccessExpressionSyntax read) =>
        read.Parent is ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0 } bound && bound.Body == read;
}
