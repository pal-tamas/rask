using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>[assembly: RaskCqrsTransport]</c> — a transport that sent queries and commands to another process, and there are
///     none to send any more.
/// </summary>
/// <remarks>Matched by name once it binds to nothing, so an attribute of the app's own of the same name is left alone.</remarks>
internal sealed class CqrsTransportShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "CqrsTransport";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.Attribute;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (RetiredSyntax.AttributeName(attribute) is not "RaskCqrsTransport" ||
            !RetiredSyntax.Unbound(context.SemanticModel, attribute, context.CancellationToken))
        {
            return null;
        }

        return (attribute.GetLocation(),
            "[RaskCqrsTransport] is retired with Rask.Cqrs' queries and commands — what another process calls is a plain "
            + "minimal API (MapGet, MapPost), and the other process calls it with an HttpClient");
    }
}
