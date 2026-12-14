using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>services.AddRaskCqrs(o =&gt; o.AddOpenBehavior(typeof(Logging&lt;,&gt;)))</c>, <c>o.AddBehavior&lt;…&gt;()</c> — a
///     pipeline behavior registered, and there is no request pipeline any more.
/// </summary>
/// <remarks>Matched when the call binds to nothing, so an <c>AddBehavior</c> of the app's own is left alone.</remarks>
internal sealed class AddBehaviorCallShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "AddBehaviorCall";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.InvocationExpression;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (invocation.Expression is not MemberAccessExpressionSyntax access ||
            access.Name.Identifier.ValueText is not ("AddBehavior" or "AddOpenBehavior") ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not null)
        {
            return null;
        }

        var verb = access.Name.Identifier.ValueText;
        return (access.Name.Identifier.GetLocation(), $"{verb} {PipelineBehaviorShape.Retired} — delete the call");
    }
}
