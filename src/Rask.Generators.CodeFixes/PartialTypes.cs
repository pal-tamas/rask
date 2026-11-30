using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// The types around a member Rask completes, made partial: a generated half — a BelongsTo's key, a HasMany's empty
// collection — joins them only when each type it sits in is declared `partial`. The keyword goes last among the type's
// modifiers, right before `class`/`record`/`struct`, where C# requires it.
internal static class PartialTypes
{
    // Marks the members whose types are made partial, so they are found again in a rewritten tree.
    public static readonly SyntaxAnnotation Member = new("Rask.PartialTypes.Member");

    // Every type around a node marked with Member made partial.
    public static SyntaxNode AroundMarked(SyntaxNode root)
    {
        var holders = root.GetAnnotatedNodes(Member)
            .SelectMany(static node => node.Ancestors().OfType<TypeDeclarationSyntax>())
            .Where(static t => !t.Modifiers.Any(SyntaxKind.PartialKeyword))
            .Distinct()
            .ToList();

        return root.ReplaceNodes(holders, static (_, rewritten) => MadePartial(rewritten));
    }

    // Whether a type around `node` is not partial, which is what a generated half cannot join.
    public static bool AnyNotPartialAround(SyntaxNode node) =>
        node.Ancestors().OfType<TypeDeclarationSyntax>().Any(static t => !t.Modifiers.Any(SyntaxKind.PartialKeyword));

    // Each node of `nodes` in `root` marked with Member.
    public static SyntaxNode Mark(SyntaxNode root, IEnumerable<SyntaxNode> nodes) =>
        root.ReplaceNodes(nodes, static (_, rewritten) => rewritten.WithAdditionalAnnotations(Member));

    // A member's modifiers with `partial` last, right before its type, each followed by a space.
    public static SyntaxTokenList WithPartial(SyntaxTokenList modifiers) =>
        SyntaxFactory.TokenList(
            modifiers.Where(static m => !m.IsKind(SyntaxKind.PartialKeyword))
                .Append(SyntaxFactory.Token(SyntaxKind.PartialKeyword))
                .Select(static m => m.WithTrailingTrivia(SyntaxFactory.Space)));

    private static TypeDeclarationSyntax MadePartial(TypeDeclarationSyntax type)
    {
        var partial = SyntaxFactory.Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(SyntaxFactory.Space);
        return type.Modifiers.Count == 0
            ? type.WithModifiers(SyntaxFactory.TokenList(partial.WithLeadingTrivia(type.Keyword.LeadingTrivia)))
                .WithKeyword(type.Keyword.WithLeadingTrivia())
            : type.WithModifiers(type.Modifiers.Add(partial));
    }
}
