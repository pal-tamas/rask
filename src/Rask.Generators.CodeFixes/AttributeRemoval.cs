using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Takes one attribute away: out of its list when the list holds others, else the whole list — and what led the list
// (indentation, a doc comment) then leads what follows it.
internal static class AttributeRemoval
{
    /// <summary>The node to replace and what replaces it, or null when the attribute sits where it cannot be taken away.</summary>
    internal static (SyntaxNode Old, SyntaxNode New)? Without(AttributeSyntax attribute)
    {
        if (attribute.Parent is not AttributeListSyntax list)
        {
            return null;
        }

        if (list.Attributes.Count > 1)
        {
            return (list, list.WithAttributes(list.Attributes.Remove(attribute)));
        }

        if (list.Parent is not MemberDeclarationSyntax member)
        {
            return null;
        }

        var first = member.AttributeLists[0] == list;
        var without = member.RemoveNode(list, SyntaxRemoveOptions.KeepNoTrivia)!;
        return (member, first ? without.WithLeadingTrivia(list.GetLeadingTrivia()) : without);
    }
}
