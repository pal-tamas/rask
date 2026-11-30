using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK203 — an aggregate or an entity declares <c>Validate()</c> or <c>ValidateDelete()</c> yielding problems: the
///     convention Rask asked by name before <c>Rules()</c> and <c>DeletionRules()</c> became overrides of its bases, and that
///     no save asks any more.
/// </summary>
/// <remarks>
///     An error, so no rule goes unasked in silence. The quick-fix makes it <c>protected override async
///     IAsyncEnumerable&lt;Problem&gt; Rules()</c> (<c>DeletionRules()</c>) and keeps its body, sync or awaited (Fix all).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredRuleConventionAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK203";

    private const string ProblemType = "Rask.Values.Problem";

    private static readonly DiagnosticDescriptor Rask203 = new(
        Id,
        "A rule method no save asks any more",
        "'{0}.{1}()' is no longer asked by a save — Rask asks the override '{2}' of its base; rename it to that override (the quick-fix keeps its body)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate's or an entity's rules are overrides of Rask's bases: Rules() for what every save asks, "
                     + "DeletionRules() for what every delete asks, each an IAsyncEnumerable<Problem> that may ask the store "
                     + "(a body with no await needs none). A Validate() or ValidateDelete() found by its name is not asked.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask203);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.Method);
    }

    /// <summary>The override a retired rule method becomes, or null for a method that is none.</summary>
    internal static string? OverrideOf(IMethodSymbol method)
    {
        if (method is not { IsStatic: false, IsGenericMethod: false, Parameters.Length: 0, ReturnType: INamedTypeSymbol { TypeArguments.Length: 1 } sequence } ||
            !string.Equals(sequence.TypeArguments[0].ToDisplayString(), ProblemType, StringComparison.Ordinal) ||
            !AggregateShape.IsMappedEntity(method.ContainingType))
        {
            return null;
        }

        var awaited = sequence.OriginalDefinition.ToDisplayString() switch
        {
            "System.Collections.Generic.IEnumerable<T>" => false,
            "System.Collections.Generic.IAsyncEnumerable<T>" => true,
            _ => (bool?)null,
        };

        var name = method.Name switch
        {
            "Validate" => "Rules",
            "ValidateDelete" when AggregateShape.IsAggregate(method.ContainingType) => "DeletionRules",
            _ => null,
        };

        if (awaited is null || name is null)
        {
            return null;
        }

        return "protected override async IAsyncEnumerable<Problem> " + name + "()";
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (OverrideOf(method) is not { } replacement)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask203, method.Locations.FirstOrDefault(), method.ContainingType.Name, method.Name, replacement));
    }
}
