using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>RASK208 — takes the retired <c>IBroadcasts</c> off the aggregate's base list.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredBroadcastsCodeFixProvider))]
[Shared]
public sealed class RetiredBroadcastsCodeFixProvider : RaskCodeFixProvider<TypeDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK208"];

    protected override string Title => "Remove IBroadcasts";

    protected override string EquivalenceKey => "RASK208_RemoveIBroadcasts";

    protected override Task<Document> FixAsync(Document document, TypeDeclarationSyntax node, CancellationToken cancellationToken) =>
        BaseListEdit.RemoveAsync(document, node, static type => type.Type is IdentifierNameSyntax { Identifier.ValueText: "IBroadcasts" }
                                                                 or QualifiedNameSyntax { Right.Identifier.ValueText: "IBroadcasts" }, cancellationToken);
}
