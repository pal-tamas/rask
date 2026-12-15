using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>host.Configure(c =&gt; c.Cqrs.Off())</c> — the browser host's switch for Rask.Cqrs, retired with it: events are
///     part of Rask.Core and always on.
/// </summary>
/// <remarks>Matched on a <c>Cqrs</c> that binds to nothing, read off Rask's <c>RaskWasmOptions</c>.</remarks>
internal sealed class CqrsBatteryShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "CqrsBattery";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.IdentifierName;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var name = (IdentifierNameSyntax)context.Node;
        if (name.Identifier.ValueText is not "Cqrs" ||
            name.Parent is not MemberAccessExpressionSyntax access ||
            access.Name != name ||
            context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not null ||
            context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type?.ToDisplayString() is not "Rask.RaskWasmOptions")
        {
            return null;
        }

        return (name.GetLocation(), "c.Cqrs is retired with Rask.Cqrs: events are part of Rask and always on in a browser app — delete the line");
    }
}
