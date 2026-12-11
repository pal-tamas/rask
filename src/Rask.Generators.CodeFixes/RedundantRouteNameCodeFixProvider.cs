using System;
using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK242 and for a bare `[RouteParam]` (CS7036: it takes a name now). A segment fills the property of
// its own name, so `[RouteParam]` / `[RouteParam("Id")]` on `Id` goes altogether; `[QueryParam("dir")]` on `Dir` keeps
// the marker and loses the name.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RedundantRouteNameCodeFixProvider))]
[Shared]
public sealed class RedundantRouteNameCodeFixProvider : RaskCodeFixProvider<AttributeSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK242", "CS7036");

    protected override string Title => "Drop the name it is read under anyway";

    protected override string EquivalenceKey => "RASK242_DropName";

    protected override Task<bool> CanFixAsync(CodeFixContext context, AttributeSyntax node) =>
        Task.FromResult(IsRouteParam(node) || (IsQueryParam(node) && node.ArgumentList is { Arguments.Count: > 0 }));

    protected override Task<Document> FixAsync(Document document, AttributeSyntax node, CancellationToken cancellationToken)
    {
        if (IsQueryParam(node))
        {
            return ReplaceNodeAsync(document, node, node.WithArgumentList(null).WithTriviaFrom(node), cancellationToken);
        }

        if (node.Parent is not AttributeListSyntax list)
        {
            return Task.FromResult(document);
        }

        if (list.Attributes.Count > 1)
        {
            return ReplaceNodeAsync(document, list, list.WithAttributes(list.Attributes.Remove(node)), cancellationToken);
        }

        // The whole list goes; what led it (indentation, a doc comment) leads what follows it instead.
        if (list.Parent is not MemberDeclarationSyntax member)
        {
            return Task.FromResult(document);
        }

        var first = member.AttributeLists[0] == list;
        var without = member.RemoveNode(list, Microsoft.CodeAnalysis.SyntaxRemoveOptions.KeepNoTrivia)!;
        if (first)
        {
            without = without.WithLeadingTrivia(list.GetLeadingTrivia());
        }

        return ReplaceNodeAsync(document, member, without, cancellationToken);
    }

    private static bool IsRouteParam(AttributeSyntax node) => Named(node, "RouteParam");

    private static bool IsQueryParam(AttributeSyntax node) => Named(node, "QueryParam");

    private static bool Named(AttributeSyntax node, string name)
    {
        var text = node.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return string.Equals(text, name, StringComparison.Ordinal) || string.Equals(text, name + "Attribute", StringComparison.Ordinal);
    }
}
