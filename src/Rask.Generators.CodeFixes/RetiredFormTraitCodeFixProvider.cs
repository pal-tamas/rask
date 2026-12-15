using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>RASK207 — takes a retired form trait off an aggregate; an edit is its own public <c>Update(…)</c>.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredFormTraitCodeFixProvider))]
[Shared]
public sealed class RetiredFormTraitCodeFixProvider : RaskCodeFixProvider<SimpleBaseTypeSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK207"];

    protected override string Title => "Take the form trait off";

    protected override string EquivalenceKey => "RASK207_RetiredFormTrait";

    protected override async Task<Document> FixAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        if (node.Parent is not BaseListSyntax list)
        {
            return document;
        }

        // The trait and the comma before it — or after it, when it is the first in the list.
        var index = list.Types.IndexOf(node);
        TextSpan span;
        if (index > 0)
        {
            span = TextSpan.FromBounds(list.Types.GetSeparator(index - 1).SpanStart, node.Span.End);
        }
        else
        {
            span = TextSpan.FromBounds(node.SpanStart, list.Types.Count > 1 ? list.Types[1].SpanStart : node.Span.End);
        }
        return document.WithText(text.WithChanges(new TextChange(span, "")));
    }
}
