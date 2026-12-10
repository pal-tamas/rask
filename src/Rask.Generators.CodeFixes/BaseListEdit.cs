using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>Takes entries off a type's base list, the list itself when none is left.</summary>
internal static class BaseListEdit
{
    /// <summary>
    ///     The type with <paramref name="added" /> last among its bases — <c>: Text(Value), IUnique</c> — the line's end kept
    ///     after it.
    /// </summary>
    internal static TypeDeclarationSyntax Appended(TypeDeclarationSyntax type, TypeSyntax added)
    {
        if (type.BaseList is not { Types.Count: > 0 } bases)
        {
            return (TypeDeclarationSyntax)type.AddBaseListTypes(SyntaxFactory.SimpleBaseType(added));
        }

        var last = bases.Types[bases.Types.Count - 1];
        var types = bases.Types.Replace(last, last.WithoutTrailingTrivia())
            .Add(SyntaxFactory.SimpleBaseType(added.WithLeadingTrivia(SyntaxFactory.Space)).WithTrailingTrivia(last.GetTrailingTrivia()));
        return type.WithBaseList(bases.WithTypes(types));
    }

    /// <summary>The type without the base-list entries <paramref name="remove" /> picks.</summary>
    internal static TypeDeclarationSyntax Without(TypeDeclarationSyntax type, Func<BaseTypeSyntax, bool> remove)
    {
        if (type.BaseList is not { } list)
        {
            return type;
        }

        var kept = list.Types.Where(t => !remove(t)).ToList();
        if (kept.Count == list.Types.Count)
        {
            return type;
        }

        if (kept.Count == 0)
        {
            // The identifier (or its type parameters / primary constructor) carries on to the open brace.
            return type.WithBaseList(null).WithIdentifier(type.Identifier.WithTrailingTrivia(list.GetTrailingTrivia()));
        }

        return type.WithBaseList(list.WithTypes(SyntaxFactory.SeparatedList(kept)));
    }

    /// <summary>Removes the entries <paramref name="remove" /> picks from <paramref name="type" />'s base list.</summary>
    internal static async Task<Document> RemoveAsync(
        Document document, TypeDeclarationSyntax type, Func<BaseTypeSyntax, bool> remove, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        return root is null ? document : document.WithSyntaxRoot(root.ReplaceNode(type, Without(type, remove)));
    }
}
