using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>record GetOrder(int Id) : IQuery&lt;Order&gt;</c>, <c>record PlaceOrder(…) : ICommand</c>,
///     <c>class GetOrderHandler : IQueryHandler&lt;GetOrder, Order&gt;</c> — a query, a command or its handler, which no
///     dispatcher runs any more.
/// </summary>
/// <remarks>
///     Matched by name once it binds to nothing, so an interface of the app's own of the same name is left alone. A job
///     handled as an <c>ICommandHandler</c> is <see cref="JobCommandHandlerShape" />'s, which has a quick-fix and runs first.
/// </remarks>
internal sealed class RequestBaseShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "RequestBase";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.SimpleBaseType;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var written = ((SimpleBaseTypeSyntax)context.Node).Type;
        if (RetiredSyntax.Name(written) is not { } named ||
            !IsRetired(named.Name, named.Arity) ||
            !RetiredSyntax.Unbound(context.SemanticModel, written, context.CancellationToken))
        {
            return null;
        }

        var on = RetiredSyntax.Declaring(written);
        return (written.GetLocation(),
            $"'{on}' is written against {named.Name}, which is retired with Rask.Cqrs' queries and commands — "
            + RetiredSyntax.ReadsAndWrites);
    }

    private static bool IsRetired(string name, int arity) => (name, arity) switch
    {
        ("IQuery", 1) or ("ICommand", 0 or 1) or ("IQueryHandler", 2) or ("ICommandHandler", 1 or 2) => true,
        _ => false,
    };
}
