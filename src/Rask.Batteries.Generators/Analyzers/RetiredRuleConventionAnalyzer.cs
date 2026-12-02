using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK203 — a rule method under a name Rask no longer asks: an aggregate's or an entity's <c>Rules()</c> (or the older
///     <c>Validate()</c>), now <c>Saving()</c>; an aggregate's <c>DeletionRules()</c> (or <c>ValidateDelete()</c>), now
///     <c>Deleting()</c>; a value object's <c>Rules()</c>, now <c>Creating()</c>.
/// </summary>
/// <remarks>
///     The hooks are named as the lifecycle events are, <c>-ing</c> before the save and <c>-ed</c> after it. An error, so no
///     rule goes unasked in silence. The quick-fix renames it and keeps its body, sync or awaited (Fix all); an aggregate's
///     <c>Rules()</c> that asks <c>IsNew</c> or <c>IsChanged(…)</c> is split into <c>Creating()</c> and
///     <c>Updating(changed)</c> where that is mechanical.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredRuleConventionAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK203";

    /// <summary>The diagnostic property that names the hook the method becomes.</summary>
    internal const string HookProperty = "Hook";

    /// <summary>The diagnostic property set for a value object's rule, whose signature is kept.</summary>
    internal const string ValueObjectProperty = "ValueObject";

    /// <summary>The diagnostic property set for an aggregate's rule, which may be split.</summary>
    internal const string AggregateProperty = "Aggregate";

    private const string ProblemType = "Rask.Values.Problem";

    private static readonly DiagnosticDescriptor Rask203 = new(
        Id,
        "A rule method Rask no longer asks",
        "'{0}.{1}()' is no longer asked — Rask asks the override '{2}'; rename it to that override (the quick-fix keeps its body)",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The rule hooks are named as the lifecycle events are, -ing before the save and -ed after it: an "
                     + "aggregate's or an entity's Saving() on every save, an aggregate's Creating() on insert, "
                     + "Updating(changed) on a change and Deleting() on delete, each an IAsyncEnumerable<Problem> that may "
                     + "ask the store; a value object's Creating() as it is made. Rules(), DeletionRules(), Validate() and "
                     + "ValidateDelete() are not asked.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask203);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.Method);
    }

    /// <summary>The hook a retired rule method becomes, or null for a method that is none.</summary>
    internal static string? HookOf(IMethodSymbol method)
    {
        if (method is not { IsStatic: false, IsGenericMethod: false, Parameters.Length: 0, ReturnType: INamedTypeSymbol { TypeArguments.Length: 1 } sequence } ||
            !string.Equals(sequence.TypeArguments[0].ToDisplayString(), ProblemType, StringComparison.Ordinal))
        {
            return null;
        }

        var shape = sequence.OriginalDefinition.ToDisplayString();
        if (AggregateShape.IsValueRecord(method.ContainingType))
        {
            // Only the override whose base went: a method of the record's own named Rules is no rule Rask asked.
            return method is { Name: "Rules", IsOverride: true, OverriddenMethod: null } &&
                   string.Equals(shape, "System.Collections.Generic.IEnumerable<T>", StringComparison.Ordinal)
                ? "Creating"
                : null;
        }

        if (!AggregateShape.IsMappedEntity(method.ContainingType) ||
            shape is not ("System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.IAsyncEnumerable<T>"))
        {
            return null;
        }

        return method.Name switch
        {
            "Validate" or "Rules" => "Saving",
            "ValidateDelete" or "DeletionRules" when AggregateShape.IsAggregate(method.ContainingType) => "Deleting",
            _ => null,
        };
    }

    private static void Analyze(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (HookOf(method) is not { } hook)
        {
            return;
        }

        var properties = ImmutableDictionary<string, string?>.Empty.Add(HookProperty, hook);
        if (string.Equals(hook, "Creating", StringComparison.Ordinal))
        {
            properties = properties.Add(ValueObjectProperty, "true");
        }
        else if (AggregateShape.IsAggregate(method.ContainingType))
        {
            properties = properties.Add(AggregateProperty, "true");
        }

        var replacement = string.Equals(hook, "Creating", StringComparison.Ordinal)
            ? "protected override IEnumerable<Problem> Creating()"
            : "protected override async IAsyncEnumerable<Problem> " + hook + "()";

        context.ReportDiagnostic(Diagnostic.Create(
            Rask203, method.Locations.FirstOrDefault(), properties, method.ContainingType.Name, method.Name, replacement));
    }
}
