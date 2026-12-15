using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>class PlaceOrderRules : IRequestValidator&lt;PlaceOrder&gt;</c>, <c>IRemoteRequestValidator</c> — a validator of a
///     request, and there are no requests to validate any more.
/// </summary>
/// <remarks>Matched by name once it binds to nothing, so an interface of the app's own of the same name is left alone.</remarks>
internal sealed class RequestValidatorShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "RequestValidator";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.SimpleBaseType;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var written = ((SimpleBaseTypeSyntax)context.Node).Type;
        if (RetiredSyntax.Name(written) is not (("IRequestValidator", 1) or ("IRemoteRequestValidator", 0)) ||
            !RetiredSyntax.Unbound(context.SemanticModel, written, context.CancellationToken))
        {
            return null;
        }

        var named = RetiredSyntax.Name(written)!.Value.Name;
        return (written.GetLocation(),
            $"'{RetiredSyntax.Declaring(written)}' is an {named}, which is retired with Rask.Cqrs' queries and commands — put "
            + "the rule on the value object, the aggregate's Rules() or a unique index");
    }
}
