using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>RASK365 — takes the setter off a stamp: <c>{ get; private set; }</c> becomes <c>{ get; }</c>.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StampSetterCodeFixProvider))]
[Shared]
public sealed class StampSetterCodeFixProvider : RaskCodeFixProvider<AccessorDeclarationSyntax>
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK365"];

    /// <inheritdoc />
    protected override string Title => "Declare the stamp '{ get; }'";

    /// <inheritdoc />
    protected override string EquivalenceKey => "RASK365_StampSetter";

    /// <inheritdoc />
    protected override async Task<Document> FixAsync(Document document, AccessorDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var start = node.GetFirstToken().GetPreviousToken().Span.End;
        return document.WithText(text.WithChanges(new TextChange(TextSpan.FromBounds(start, node.Span.End), "")));
    }
}
