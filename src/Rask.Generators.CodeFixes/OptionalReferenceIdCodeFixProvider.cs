using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK326 — the typed <c>Id</c> of an optional reference read without proof it is set: <c>f.Vehicle.Id</c> becomes
///     <c>f.Vehicle?.Id</c>. Fix All works across documents, projects and the solution (the batch fixer).
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OptionalReferenceIdCodeFixProvider))]
[Shared]
public sealed class OptionalReferenceIdCodeFixProvider : RaskCodeFixProvider<MemberAccessExpressionSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK326");

    protected override string Title => "Read the id with '?.'";

    protected override string EquivalenceKey => "RASK326_NullConditionalId";

    protected override async Task<Document> FixAsync(Document document, MemberAccessExpressionSyntax node, CancellationToken cancellationToken)
    {
        // `a.Id.Value` is one chain: `a?.Id.Value` reads it all as null for none, which a conditional access in the middle of
        // a member access would not parse as. So the chain is rewritten as text and read again.
        SyntaxNode top = node;
        while (top.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax or ElementAccessExpressionSyntax &&
               IsReceiver(top))
        {
            top = top.Parent!;
        }

        var written = top.ToFullString().Insert(node.OperatorToken.SpanStart - top.FullSpan.Start, "?");
        var rewritten = SyntaxFactory.ParseExpression(written);
        return await ReplaceNodeAsync(document, top, rewritten, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsReceiver(SyntaxNode child) => child.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == child,
        InvocationExpressionSyntax call => call.Expression == child,
        ElementAccessExpressionSyntax element => element.Expression == child,
        _ => false,
    };
}
