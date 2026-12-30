using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK388 — an id is bound and nothing says which rows it is picked from: <c>Ui.Field.Bind(() =&gt; r.Company)</c> with no control
///     inside, <c>Ui.Combobox.Bind(() =&gt; r.Company)</c> with no <c>Items</c> and no rows written.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class IdWithoutChoicesAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK388: An id is bound without the rows it is picked from.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// Ui.Field.Bind(() => r.Company)   // RASK388: a CompanyId is no text to type
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// Ui.Field.Bind(() => r.Company)[Ui.Combobox.Items(Company.Choices(c => c.Name))]
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask388 = new(
        "RASK388",
        "An id is bound without the rows it is picked from",
        "{0} is an id, picked from rows: write {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        "A field draws its control from the member's type, and an id has none to draw: the reader picks a row, and which rows there are is "
        + "the page's to say. A list with no rows would open empty.",
        DiagnosticHelp.Link("RASK388"));

    private const string Field = "Rask.UiBoundField`1";
    private static readonly ImmutableArray<string> Lists = ["Rask.UiBoundCombobox`1", "Rask.UiBoundSelect`1"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask388);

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

            var lists = Lists.Select(start.Compilation.GetTypeByMetadataName).OfType<INamedTypeSymbol>().ToImmutableArray();
            start.RegisterSyntaxNodeAction(ctx => Analyze(ctx, field, lists), SyntaxKind.InvocationExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol field, ImmutableArray<INamedTypeSymbol> lists)
    {
        var bind = (InvocationExpressionSyntax)context.Node;
        if (bind.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Bind" } step
            || context.SemanticModel.GetTypeInfo(bind, context.CancellationToken).Type is not INamedTypeSymbol { IsGenericType: true } control
            || !IsId(control.TypeArguments[0]))
        {
            return;
        }

        var isField = SymbolEqualityComparer.Default.Equals(control.OriginalDefinition, field);
        if (!isField && !lists.Contains(control.OriginalDefinition, SymbolEqualityComparer.Default))
        {
            return;
        }

        var (steps, children) = KitChain.Rest(bind);
        var said = isField
            ? KitChain.HoldsControl(children)
            : children is not null || steps.Contains("Items", System.StringComparer.Ordinal);
        if (!said)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask388, step.Name.GetLocation(), KitChain.Member(bind) ?? control.TypeArguments[0].Name, isField ? "[Ui.Combobox.Items(…)] after it, with the rows" : ".Items(…) with them"));
        }
    }

    // A typed id (a struct named …Id around one Value) or a Guid, each with or without `?`.
    private static bool IsId(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type is { TypeKind: TypeKind.Struct, Name: "Guid", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } }
            || (type is INamedTypeSymbol { TypeKind: TypeKind.Struct, IsGenericType: false } held
                && held.Name.EndsWith("Id", System.StringComparison.Ordinal)
                && held.GetMembers("Value").OfType<IPropertySymbol>().Any(static p => p.DeclaredAccessibility == Accessibility.Public && !p.IsStatic));
    }
}
