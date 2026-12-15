using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK349, a retired <c>[LocalOnly]</c>: the attribute is deleted — out of its list when the list holds others, else
///     the whole list.
/// </summary>
/// <remarks>Offered for this one shape of RASK349; the analyzer names the shape that fired.</remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(LocalOnlyCodeFixProvider))]
[Shared]
public sealed class LocalOnlyCodeFixProvider : RaskCodeFixProvider<AttributeSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK349");

    protected override string Title => "Delete [LocalOnly]";

    protected override string EquivalenceKey => "RASK349_LocalOnly";

    protected override Task<bool> CanFixAsync(CodeFixContext context, AttributeSyntax node) =>
        Task.FromResult(
            context.Diagnostics[0].Properties.TryGetValue("Shape", out var shape) &&
            string.Equals(shape, "LocalOnly", System.StringComparison.Ordinal) &&
            AttributeRemoval.Without(node) is not null);

    protected override Task<Document> FixAsync(Document document, AttributeSyntax node, CancellationToken cancellationToken) =>
        AttributeRemoval.Without(node) is { } removed
            ? ReplaceNodeAsync(document, removed.Old, removed.New, cancellationToken)
            : Task.FromResult(document);
}
