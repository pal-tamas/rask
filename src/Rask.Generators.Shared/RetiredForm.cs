using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     A <c>Form.For(Driver.Update, id)</c>, which is retired, as it is written: the entry it was over, the id of the one it
///     changed, and the request the entry takes. Shared by the analyzer that reports it and the quick-fix that rewrites it.
/// </summary>
internal sealed class RetiredForm
{
    private RetiredForm(ExpressionSyntax step, ExpressionSyntax? id, INamedTypeSymbol? aggregate, INamedTypeSymbol? request) =>
        (Step, Id, Aggregate, Request) = (step, id, aggregate, request);

    /// <summary>The entry, as it is written: <c>Driver.Update</c>.</summary>
    public ExpressionSyntax Step { get; }

    /// <summary>The id of the stored one, or null for a new one's form.</summary>
    public ExpressionSyntax? Id { get; }

    /// <summary>The aggregate the entry is of, or null where it is written another way.</summary>
    public INamedTypeSymbol? Aggregate { get; }

    /// <summary>The request the entry takes, or null where it has none.</summary>
    public INamedTypeSymbol? Request { get; }

    /// <summary>The call as a retired form, or null for any other call.</summary>
    /// <param name="call">The call.</param>
    /// <param name="model">The semantic model of its tree.</param>
    /// <param name="cancellationToken">Cancels the look-up.</param>
    /// <returns>The form, or null.</returns>
    public static RetiredForm? Of(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "For" } access ||
            call.ArgumentList.Arguments is not { Count: 1 or 2 } arguments ||
            !IsFormSeed(access.Expression, model, cancellationToken) ||
            model.GetSymbolInfo(call, cancellationToken).Symbol is not null)
        {
            return null;
        }

        var step = arguments[0].Expression;
        var id = arguments.Count == 2 ? arguments[1].Expression : null;
        var aggregate = step is MemberAccessExpressionSyntax entry &&
                        model.GetSymbolInfo(entry.Expression, cancellationToken).Symbol is INamedTypeSymbol type && IsAggregate(type)
            ? type
            : null;
        return new RetiredForm(step, id, aggregate, aggregate is null ? null : RequestOf(aggregate, ((MemberAccessExpressionSyntax)step).Name.Identifier.ValueText));
    }

    /// <summary>Whether <paramref name="type" /> derives from <c>Rask.Data.Aggregate&lt;TId&gt;</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>Whether it is an aggregate root.</returns>
    public static bool IsAggregate(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Aggregate", ContainingNamespace: { Name: "Data", ContainingNamespace.Name: "Rask" } })
            {
                return true;
            }
        }

        return false;
    }

    // `Form` as a component's own entry is — of the type RaskSeed_Form — or bound to nothing, where the document at hand does not
    // see the entry the generator gives the component.
    private static bool IsFormSeed(ExpressionSyntax receiver, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetTypeInfo(receiver, cancellationToken).Type switch
        {
            { Name: "RaskSeed_Form", ContainingNamespace: { Name: "Core", ContainingNamespace.Name: "Rask" } } => true,
            null or IErrorTypeSymbol => receiver is IdentifierNameSyntax { Identifier.ValueText: "Form" } &&
                                        model.GetSymbolInfo(receiver, cancellationToken).Symbol is null,
            _ => false,
        };

    // The request nested under the step's name, or the one the opener of that name takes.
    private static INamedTypeSymbol? RequestOf(INamedTypeSymbol aggregate, string step) =>
        aggregate.GetTypeMembers(step + "Request").FirstOrDefault()
        ?? aggregate.GetMembers(step).OfType<IMethodSymbol>()
            .Select(static m => m.Parameters.FirstOrDefault()?.Type as INamedTypeSymbol)
            .FirstOrDefault(t => t is not null && t.Name.EndsWith("Request", StringComparison.Ordinal) && SymbolEqualityComparer.Default.Equals(t.ContainingType, aggregate));
}
