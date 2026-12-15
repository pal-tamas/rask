using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>await Dispatcher.Query(new GetOrder(id))</c>, <c>await dispatcher.Send(new PlaceOrder(…))</c> — a query or a
///     command sent through the dispatcher, which publishes events now and nothing else.
/// </summary>
/// <remarks>
///     Matched when the call binds to nothing and is made on Rask's <c>Events</c> or <c>IEvents</c>, which Rask.Cqrs'
///     <c>Dispatcher</c> and <c>IDispatcher</c> became — or on a <c>Dispatcher</c> or an <c>IDispatcher</c> that binds to
///     nothing at all — so a <c>Query</c> or <c>Send</c> of the app's own is left alone.
/// </remarks>
internal sealed class DispatchCallShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "DispatchCall";

    private const string Events = "Rask";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.InvocationExpression;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Query" or "Send" } access ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not null ||
            !IsDispatcher(context.SemanticModel, access.Expression, context.CancellationToken))
        {
            return null;
        }

        var verb = access.Name.Identifier.ValueText;
        return (access.Name.Identifier.GetLocation(),
            $"{verb} on the dispatcher is retired with Rask.Cqrs' queries and commands — " + RetiredSyntax.ReadsAndWrites);
    }

    // Rask's Events (the static class) or an IEvents; or a Dispatcher or an IDispatcher that binds to nothing.
    private static bool IsDispatcher(SemanticModel model, ExpressionSyntax receiver, System.Threading.CancellationToken ct)
    {
        if (model.GetSymbolInfo(receiver, ct).Symbol is INamedTypeSymbol type)
        {
            return IsRasks(type, "Events");
        }

        if (model.GetTypeInfo(receiver, ct).Type is INamedTypeSymbol { TypeKind: not TypeKind.Error } typed)
        {
            return IsRasks(typed, "IEvents");
        }

        if (model.GetTypeInfo(receiver, ct).Type is INamedTypeSymbol { Name: "IDispatcher" })
        {
            return true;
        }

        return receiver is IdentifierNameSyntax { Identifier.ValueText: "Dispatcher" }
               || receiver is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Dispatcher" };
    }

    private static bool IsRasks(INamedTypeSymbol type, string name) =>
        string.Equals(type.Name, name, System.StringComparison.Ordinal) && type.ContainingNamespace?.ToDisplayString() is Events;
}
