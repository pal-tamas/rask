using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The one subscription shape, held: RASK205 — an <c>On(E)</c> that changes another aggregate itself instead of calling its
///     entry; RASK208 — <c>IBroadcasts</c>, retired now a live page's save announces itself.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EventShapeAnalyzer : DiagnosticAnalyzer
{
    internal static readonly DiagnosticDescriptor Rask205 = new(
        "RASK205",
        "An event handler changes another aggregate itself",
        "'{0}.On' calls '{1}.{2}' on a {1} it holds: change another aggregate through its entry ('{1}.{2}(id, …)'), in its own transaction",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "An On(E) changes at most its own aggregate. Another aggregate is changed by its own operation's entry, "
                     + "which loads it, asks its rules and saves it alone; calling its method on an instance the handler "
                     + "loaded skips the entry and writes two aggregates as one. The step X.Where(where).ForEach(x => x.Step(…)) "
                     + "runs on the instance it loaded is let through: ForEach is the entry, saving each one alone.",
        helpLinkUri: DiagnosticHelp.Link("RASK205"));

    internal static readonly DiagnosticDescriptor Rask208 = new(
        "RASK208",
        "IBroadcasts is retired",
        "'{0}' says IBroadcasts, which is retired: a save of any aggregate a live page reads refreshes that page — remove it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A save announces itself to every page whose live query reads the aggregate, and to none otherwise, so "
                     + "there is nothing left to declare.",
        helpLinkUri: DiagnosticHelp.Link("RASK208"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Rask205, Rask208);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterCompilationStartAction(static start =>
        {
            // Only where Rask.Data is referenced: an app of its own may well name an IBroadcasts of its own.
            if (RetiredMarkerName.ReferencesRaskData(start.Compilation))
            {
                start.RegisterSyntaxNodeAction(AnalyzeBroadcasts, SyntaxKind.SimpleBaseType);
            }
        });
    }

    // IBroadcasts is gone from Rask.Data, so the name binds to nothing: it is matched as written, and reported on the type.
    private static void AnalyzeBroadcasts(SyntaxNodeAnalysisContext context)
    {
        var baseType = (SimpleBaseTypeSyntax)context.Node;
        if (string.Equals(RetiredMarkerName.Of(baseType.Type), "IBroadcasts", StringComparison.Ordinal) &&
            baseType.Parent?.Parent is TypeDeclarationSyntax declaration &&
            RetiredMarkerName.IsRetired(context.SemanticModel, baseType.Type, context.Compilation, context.CancellationToken))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask208, declaration.Identifier.GetLocation(), declaration.Identifier.ValueText));
        }
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (context.ContainingSymbol is not IMethodSymbol { Name: "On" } handler ||
            !EventHandlerGenerator.IsHandler(handler) ||
            invocation.TargetMethod is not { IsStatic: false, MethodKind: MethodKind.Ordinary } target ||
            invocation.Instance?.Type is not INamedTypeSymbol held ||
            !AggregateShape.IsAggregate(held) ||
            SymbolEqualityComparer.Default.Equals(held, handler.ContainingType) ||
            !SymbolEqualityComparer.Default.Equals(target.ContainingType, held) ||
            target.DeclaredAccessibility != Accessibility.Public ||
            IsForEachStep(invocation))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask205, invocation.Syntax.GetLocation(), handler.ContainingType.Name, held.Name, target.Name));
    }

    /// <summary>
    ///     Whether <paramref name="invocation" /> is the step <c>X.Where(where).ForEach(x =&gt; x.Step(…))</c> runs on the
    ///     aggregate it loaded: its instance is the parameter of the lambda handed to <c>ForEach</c>, which loads each one,
    ///     asks its rules and saves it on its own — the entry, not an instance the handler holds.
    /// </summary>
    private static bool IsForEachStep(IInvocationOperation invocation)
    {
        var instance = invocation.Instance;
        while (instance is IConversionOperation conversion)
        {
            instance = conversion.Operand;
        }

        if (instance is not IParameterReferenceOperation { Parameter.ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } lambda })
        {
            return false;
        }

        for (var operation = invocation.Parent; operation is not null; operation = operation.Parent)
        {
            if (operation is not IAnonymousFunctionOperation function || !SymbolEqualityComparer.Default.Equals(function.Symbol, lambda))
            {
                continue;
            }

            var argument = function.Parent;
            while (argument is IDelegateCreationOperation or IConversionOperation)
            {
                argument = argument.Parent;
            }

            return argument is IArgumentOperation { Parent: IInvocationOperation { TargetMethod.Name: "ForEach" } forEach } &&
                   IsAggregateWalk(forEach);
        }

        return false;
    }

    // ForEach of Rask.Data.AggregatePages, or the one generated on the query of a read face (X.Where(…)): called on the
    // walk or the query itself, as an extension method over the query, or declared in a read face's ReadAccess class.
    private static bool IsAggregateWalk(IInvocationOperation forEach)
    {
        var receiver = forEach.Instance?.Type ??
                       (forEach.TargetMethod.IsExtensionMethod && forEach.Arguments.Length > 0 ? forEach.Arguments[0].Value.Type : null);
        for (var type = receiver; type is not null; type = type.BaseType)
        {
            if (IsRaskData(type, "ModelQuery") || IsRaskData(type, "AggregatePages"))
            {
                return true;
            }
        }

        for (var type = forEach.TargetMethod.ContainingType; type is not null; type = type.ContainingType)
        {
            if (IsRaskData(type, "AggregatePages") || type.Name.EndsWith("ReadAccess", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRaskData(ITypeSymbol type, string name) =>
        string.Equals(type.Name, name, StringComparison.Ordinal) &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
}
