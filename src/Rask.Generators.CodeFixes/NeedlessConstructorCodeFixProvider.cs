using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK149 — deletes an aggregate's or an entity's empty <c>private X() { }</c>, with the comments that sit on it.
/// </summary>
/// <remarks>
///     The line goes whole: its indent, a comment before it or after it on the line. When it was the type's first member,
///     the blank line that followed it goes too, so the type does not open on an empty line.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NeedlessConstructorCodeFixProvider))]
[Shared]
public sealed class NeedlessConstructorCodeFixProvider : RaskCodeFixProvider<ConstructorDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK149"];

    protected override string Title => "Delete the constructor";

    protected override string EquivalenceKey => "RASK149_DeleteConstructor";

    protected override async Task<Document> FixAsync(
        Document document, ConstructorDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var tracked = root.TrackNodes(node);
        var next = node.GetLastToken().GetNextToken();
        if (node.GetFirstToken().GetPreviousToken().IsKind(SyntaxKind.OpenBraceToken) &&
            next.LeadingTrivia.Count > 0 &&
            next.LeadingTrivia[0].IsKind(SyntaxKind.EndOfLineTrivia))
        {
            tracked = tracked.ReplaceToken(tracked.FindToken(next.SpanStart), next.WithLeadingTrivia(next.LeadingTrivia.Skip(1)));
        }

        var removed = tracked.RemoveNode(tracked.GetCurrentNode(node)!, SyntaxRemoveOptions.KeepNoTrivia);
        return removed is null ? document : document.WithSyntaxRoot(removed);
    }
}
