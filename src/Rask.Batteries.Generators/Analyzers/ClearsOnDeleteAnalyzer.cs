using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK363 — <c>b.Reference(x =&gt; x.Vehicle).ClearsOnDelete()</c> on a reference that cannot be empty
///     (<c>References&lt;Vehicle&gt;</c>): a delete has nothing to clear it to. The model refuses it as it is built too.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ClearsOnDeleteAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK363";

    private const string Extensions = "Rask.Data.ReferenceBuilderExtensions";

    private static readonly DiagnosticDescriptor Rask363 = new(
        Id,
        "ClearsOnDelete on a reference that cannot be empty",
        "'{0}' cannot be empty, so a delete has nothing to clear it to — declare it References<{1}>?, or drop ClearsOnDelete() and let the delete be refused while it is named",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "ClearsOnDelete() sets a reference to null when the row it names is deleted. A required References<X> holds "
                     + "no null: its target's delete is refused while it is named, naming who uses it.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask363);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(Extensions) is not null)
            {
                start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
            }
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ClearsOnDelete" } clears ||
            !IsExtension(context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol, "ClearsOnDelete") ||
            clears.Expression is not InvocationExpressionSyntax reference ||
            context.SemanticModel.GetSymbolInfo(reference, context.CancellationToken).Symbol is not IMethodSymbol { Name: "Reference" } method ||
            !IsExtension(method, "Reference") ||
            Held(method) is not INamedTypeSymbol held ||
            held.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return;
        }

        var target = held.TypeArguments.Length == 1 ? held.TypeArguments[0].Name : "T";
        var named = reference.ArgumentList.Arguments.FirstOrDefault()?.Expression is LambdaExpressionSyntax { Body: ExpressionSyntax body }
            ? body.ToString()
            : reference.ToString();

        context.ReportDiagnostic(Diagnostic.Create(Rask363, clears.Name.GetLocation(), named, target));
    }

    private static bool IsExtension(ISymbol? symbol, string name) =>
        symbol is IMethodSymbol method &&
        string.Equals(method.Name, name, StringComparison.Ordinal) &&
        string.Equals((method.ReducedFrom ?? method).ContainingType?.ToDisplayString(), Extensions, StringComparison.Ordinal);

    // Expression<Func<TEntity, References<X>>> → References<X>; the nullable overload's → References<X>?.
    private static ITypeSymbol? Held(IMethodSymbol reference)
    {
        var parameter = (reference.ReducedFrom is null ? reference.Parameters.LastOrDefault() : reference.Parameters.FirstOrDefault())?.Type;
        return parameter is INamedTypeSymbol { TypeArguments.Length: 1 } expression &&
               expression.TypeArguments[0] is INamedTypeSymbol { TypeArguments.Length: 2 } func
            ? func.TypeArguments[1]
            : null;
    }
}
