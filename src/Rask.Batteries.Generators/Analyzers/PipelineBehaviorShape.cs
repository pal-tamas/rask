using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>class Logging&lt;TRequest, TResult&gt; : IPipelineBehavior&lt;TRequest, TResult&gt;</c> — a behavior around every
///     request, and there are no requests to wrap any more.
/// </summary>
/// <remarks>Matched by name once it binds to nothing, so an interface of the app's own of the same name is left alone.</remarks>
internal sealed class PipelineBehaviorShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "PipelineBehavior";

    /// <summary>What every retired pipeline shape says.</summary>
    internal const string Retired =
        "is retired with Rask.Cqrs' queries and commands, and has no replacement: there is no request pipeline to wrap";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.SimpleBaseType;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var written = ((SimpleBaseTypeSyntax)context.Node).Type;
        if (RetiredSyntax.Name(written) is not ("IPipelineBehavior", 2) ||
            !RetiredSyntax.Unbound(context.SemanticModel, written, context.CancellationToken))
        {
            return null;
        }

        return (written.GetLocation(), $"'{RetiredSyntax.Declaring(written)}' is an IPipelineBehavior, which {Retired}");
    }
}
