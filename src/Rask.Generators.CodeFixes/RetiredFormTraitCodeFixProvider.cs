using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK207 — takes a retired form trait off an aggregate: <c>IHasForm</c> and <c>IHasUpdateForm</c> become
///     <c>IUpdatable</c> (unless it says that already), so the edit stays; <c>IHasCreateForm</c> goes.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredFormTraitCodeFixProvider))]
[Shared]
public sealed class RetiredFormTraitCodeFixProvider : RaskCodeFixProvider<SimpleBaseTypeSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK207"];

    protected override string Title => "Take the form trait off";

    protected override string EquivalenceKey => "RASK207_RetiredFormTrait";

    protected override async Task<Document> FixAsync(Document document, SimpleBaseTypeSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        if (model is null || node.Parent is not BaseListSyntax list || node.Parent.Parent is not ClassDeclarationSyntax declaration ||
            model.GetDeclaredSymbol(declaration, cancellationToken) is not INamedTypeSymbol aggregate)
        {
            return document;
        }

        var trait = node.Type switch
        {
            QualifiedNameSyntax qualified => qualified.Right,
            AliasQualifiedNameSyntax alias => alias.Name,
            SimpleNameSyntax simple => simple,
            _ => null,
        };
        var updatable = trait is not null && !string.Equals(trait.Identifier.ValueText, "IHasCreateForm", System.StringComparison.Ordinal) &&
                        !UpdatableMarker.Says(aggregate);
        if (updatable)
        {
            return document.WithText(text.WithChanges(new TextChange(trait!.Span, "IUpdatable")));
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
