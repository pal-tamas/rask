using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK203 — a rule method of an aggregate or an entity under a name Rask does not ask: <c>Rules()</c> or
///     <c>Validate()</c> for <c>Saving()</c>; <c>ChangeRules()</c> for <c>Updating(Changes changed)</c>;
///     <c>DeletionRules()</c> or an aggregate's <c>ValidateDelete()</c> for <c>Deleting()</c>. A value object's
///     <c>Rules()</c> keeps its name: a value has no lifecycle.
/// </summary>
/// <remarks>
///     The hooks are named as the lifecycle events are, <c>-ing</c> before the save and <c>-ed</c> after it. An error, so no
///     rule goes unasked in silence.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RuleConventionAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK203";

    private const string ProblemType = "Rask.Values.Problem";

    /// <summary>A rule method Rask does not ask: '{0}.{1}()' is not asked — Rask asks the override '{2}'.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Shipped { get; private set; }
    ///
    ///     private async IAsyncEnumerable<Problem> ValidateDelete()   // RASK203
    ///     {
    ///         if (Shipped) yield return Problem.Whole("A shipped order stays.");
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public bool Shipped { get; private set; }
    ///
    ///     protected override async IAsyncEnumerable<Problem> Deleting()
    ///     {
    ///         if (Shipped) yield return Problem.Whole("A shipped order stays.");
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask203 = new(
        Id,
        "A rule method Rask does not ask",
        "'{0}.{1}()' is not asked — Rask asks the override '{2}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The rule hooks are named as the lifecycle events are, -ing before the save and -ed after it: an "
                     + "aggregate's or an entity's Saving() on every save, Creating() on insert, Updating(Changes changed) "
                     + "on a change of a stored one and Deleting() on delete, each an IAsyncEnumerable<Problem> that may ask "
                     + "the store. Rules(), ChangeRules(), DeletionRules(), Validate() and ValidateDelete() on an aggregate "
                     + "or an entity are not asked.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask203);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(Analyze, SymbolKind.Method);
    }

    /// <summary>The hook such a rule method stands for, or null for a method that is none.</summary>
    internal static string? HookOf(IMethodSymbol method)
    {
        if (method is not { IsStatic: false, IsGenericMethod: false, Parameters.Length: 0, ReturnType: INamedTypeSymbol { TypeArguments.Length: 1 } sequence } ||
            !string.Equals(sequence.TypeArguments[0].ToDisplayString(), ProblemType, StringComparison.Ordinal) ||
            sequence.OriginalDefinition.ToDisplayString() is not ("System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.IAsyncEnumerable<T>") ||
            !AggregateShape.IsMappedEntity(method.ContainingType))
        {
            return null;
        }

        return method.Name switch
        {
            "Validate" or "Rules" => "Saving",
            "ChangeRules" => "Updating",
            "DeletionRules" => "Deleting",
            "ValidateDelete" when AggregateShape.IsAggregate(method.ContainingType) => "Deleting",
            _ => null,
        };
    }

    /// <summary>The signature the hook is declared with.</summary>
    internal static string Signature(string hook) =>
        "protected override async IAsyncEnumerable<Problem> " + (string.Equals(hook, "Updating", StringComparison.Ordinal) ? "Updating(Changes changed)" : hook + "()");

    private static void Analyze(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (HookOf(method) is not { } hook)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask203, method.Locations.FirstOrDefault(), method.ContainingType.Name, method.Name, Signature(hook)));
    }
}
