using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK384: `await Save().ConfigureAwait(false)` becomes `await Save()`, which comes back to the page.
//
// Not offered for ConfigureAwaitOptions: they say more than where to go on (SuppressThrowing), which taking the call away
// would lose.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(LeftThePageCodeFixProvider))]
[Shared]
public sealed class LeftThePageCodeFixProvider : RaskCodeFixProvider<InvocationExpressionSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK384"];

    protected override string Title => "Remove ConfigureAwait(false)";

    protected override string EquivalenceKey => "RASK384_RemoveConfigureAwait";

    protected override Task<bool> CanFixAsync(CodeFixContext context, InvocationExpressionSyntax node) =>
        Task.FromResult(node.ArgumentList.Arguments.Count == 1
                        && node.ArgumentList.Arguments[0].Expression.IsKind(SyntaxKind.FalseLiteralExpression)
                        && node.Expression is MemberAccessExpressionSyntax);

    // What stands before the dot, with the line break a chain over several lines had there gone with the call.
    protected override Task<Document> FixAsync(Document document, InvocationExpressionSyntax node, CancellationToken cancellationToken) =>
        ReplaceNodeAsync(
            document, node, ((MemberAccessExpressionSyntax)node.Expression).Expression.WithTrailingTrivia(node.GetTrailingTrivia()),
            cancellationToken);
}
