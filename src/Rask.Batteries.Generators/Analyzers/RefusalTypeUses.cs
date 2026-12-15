using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     The names a compilation uses as a type somewhere a <c>new X()</c> is not: a <c>catch (X)</c>, a <c>typeof(X)</c>,
///     a generic argument (<c>Assert.Throws&lt;X&gt;</c>), an <c>is X</c>, a declaration. A refusal class named there is
///     caught or asserted by its type, which <c>Conflict.When</c> would no longer throw.
/// </summary>
/// <remarks>
///     By name, not by symbol — an analyzer may not bind another file — so a local or a member of the same name keeps a
///     class too: a missed rewrite, never a wrong one. A member access (<c>Texts.X</c>), a call, a <c>nameof</c> and a
///     documentation comment are not a use as a type.
/// </remarks>
internal static class RefusalTypeUses
{
    public static ImmutableHashSet<string> Names(Compilation compilation, CancellationToken cancellationToken)
    {
        var names = ImmutableHashSet.CreateBuilder<string>(System.StringComparer.Ordinal);
        foreach (var tree in compilation.SyntaxTrees)
        {
            foreach (var name in tree.GetRoot(cancellationToken).DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (IsTypeUse(name))
                {
                    names.Add(name.Identifier.ValueText);
                }
            }
        }

        return names.ToImmutable();
    }

    private static bool IsTypeUse(IdentifierNameSyntax name)
    {
        SyntaxNode node = name;
        while (node.Parent is QualifiedNameSyntax qualified && qualified.Right == node)
        {
            node = qualified;
        }

        return node.Parent switch
        {
            ObjectCreationExpressionSyntax created => created.Type != node,
            MemberAccessExpressionSyntax => false,
            InvocationExpressionSyntax call => call.Expression != node,
            ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } } => false,
            _ => true,
        };
    }
}
