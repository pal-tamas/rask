using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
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
    ///     private readonly Signup Model = new();
    ///
    ///     protected override Component? Render() =>
    ///         Ui.Form.Model(Model)[Ui.Input.Bind(() => Model.Name)];   // RASK385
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
    ///     private readonly Signup Model = new();
    ///
    ///     protected override Component? Render() =>
    ///         Ui.Form.Model(Model)[r => [Ui.Input.Bind(() => r.Name)]];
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

    private static readonly ImmutableArray<string> Forms = ["Rask.Old.UiForm`1", "Rask.Core.Forms.QueryForm`1"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask385);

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
}
