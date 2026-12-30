using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK184 — an aggregate or an entity throws <c>new InvalidOperationException(…)</c> or
///     <c>new ArgumentException(…)</c>: a rule said no in a way no form can show.
/// </summary>
/// <remarks>
///     A refusal is a case of the app's own deriving <c>Rask.Conflict</c> (or <c>UnprocessableContent</c>, <c>NotFound</c>,
///     <c>Forbidden</c>) with its <c>Sentence</c>, which Rask says where the person reads it; anything else is a failed
///     request the person sees as an error. Only those two exact types are reported: a subclass
///     (<c>ArgumentNullException</c>, <c>ArgumentOutOfRangeException</c>) is a guard against a caller's mistake, not a
///     rule. A broken invariant — a programming error, never a rule the person at the screen could act on — throws
///     <c>System.Diagnostics.UnreachableException</c>, which is not reported either. Reported only when the compilation
///     has <c>Rask.Conflict</c>. A suggestion by default; a warning
///     under <c>&lt;RaskStrict&gt;</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RuleExceptionAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK184: An aggregate refuses with an exception no form can show.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public int Quantity { get; private set; }
    ///
    ///     public void Ship()
    ///     {
    ///         if (Quantity == 0) throw new InvalidOperationException("Nothing to ship.");   // RASK184
    ///     }
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class NothingToShip : Conflict
    /// {
    ///     public override string Sentence => "Nothing to ship.";
    /// }
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public int Quantity { get; private set; }
    ///
    ///     public void Ship()
    ///     {
    ///         if (Quantity == 0) throw new NothingToShip();
    ///     }
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask184 = new(
        "RASK184",
        "An aggregate refuses with an exception no form can show",
        "'{0}' thrown in '{1}' reaches the person as a failed request — throw a case of your own deriving Rask.Conflict, with its Sentence",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A rule of an aggregate or an entity that says no is a refusal for the person at the screen: "
                     + "a case of the app's own deriving Rask.Conflict (sealed class AlreadyShipped : Conflict, its "
                     + "Sentence overridden), which Rask says in a toast, a form's messages or a 409. An InvalidOperationException or an ArgumentException is a "
                     + "failed request instead. A broken invariant, a programming error no one at the screen can act "
                     + "on, throws System.Diagnostics.UnreachableException, which is not reported. A suggestion by "
                     + "default; a warning under <RaskStrict>.",
        helpLinkUri: DiagnosticHelp.Link("RASK184"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask184);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Conflict") is null)
            {
                return;
            }

            start.RegisterOperationAction(Analyze, OperationKind.Throw);
        });
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var thrown = (IThrowOperation)context.Operation;
        if (thrown.Exception?.WithoutImplicitConversion() is IObjectCreationOperation { Type: INamedTypeSymbol type } creation &&
            IsRuleException(type) &&
            DomainCode.EntityOf(context.ContainingSymbol) is { } entity)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask184, creation.Syntax.GetLocation(), type.Name, entity.Name));
        }
    }

    private static bool IsRuleException(INamedTypeSymbol type) =>
        type is { Name: "InvalidOperationException" or "ArgumentException", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } };
}
