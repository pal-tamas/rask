using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK243: `Go.To(Routes.DriversPage(…))` → `Routes.DriversPage(…).Go()`, a `.Replacing()` after it kept.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(GoToRouteCodeFixProvider))]
[Shared]
public sealed class GoToRouteCodeFixProvider : RaskCodeFixProvider<InvocationExpressionSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK243");

    protected override string Title => "Go to the route with its own Go()";

    protected override string EquivalenceKey => "RASK243_RouteGo";

    protected override Task<bool> CanFixAsync(CodeFixContext context, InvocationExpressionSyntax node) =>
        Task.FromResult(node.ArgumentList.Arguments.Count == 1);

    protected override Task<Document> FixAsync(Document document, InvocationExpressionSyntax node, CancellationToken cancellationToken)
    {
        var route = node.ArgumentList.Arguments[0].Expression.WithoutTrivia();
        var receiver = route is InvocationExpressionSyntax or MemberAccessExpressionSyntax or IdentifierNameSyntax
            or ElementAccessExpressionSyntax or ParenthesizedExpressionSyntax
            ? route
            : SyntaxFactory.ParenthesizedExpression(route);
        var go = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver, SyntaxFactory.IdentifierName("Go")))
            .WithTriviaFrom(node);
        return ReplaceNodeAsync(document, node, go, cancellationToken);
    }
}
