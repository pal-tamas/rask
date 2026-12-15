using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>[LocalOnly] record OrderPlaced(…) : IEvent</c> — kept a message off the wire of a transport, and nothing travels
///     any more: every message is local. The quick-fix deletes the attribute.
/// </summary>
/// <remarks>Matched by name once it binds to nothing, so an attribute of the app's own of the same name is left alone.</remarks>
internal sealed class LocalOnlyShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />, which the quick-fix picks its rewrite by.</summary>
    internal const string ShapeName = "LocalOnly";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.Attribute;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (RetiredSyntax.AttributeName(attribute) is not ShapeName ||
            !RetiredSyntax.Unbound(context.SemanticModel, attribute, context.CancellationToken))
        {
            return null;
        }

        return (attribute.GetLocation(),
            "[LocalOnly] is retired: nothing crosses a process any more, so every message is local — delete the attribute");
    }
}
