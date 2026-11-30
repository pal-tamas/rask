using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     <c>IUpdatable</c> added to an aggregate's base list — RASK137's fix, and RASK138's when it renames a <c>Change</c>
///     to <c>Update</c> — written bare where <c>Rask.Data</c> is in scope, fully qualified elsewhere.
/// </summary>
internal static class UpdatableMarker
{
    private const string Name = "IUpdatable";
    private const string Namespace = "Rask.Data";

    /// <summary>Whether <paramref name="aggregate" /> says <c>IUpdatable</c> already.</summary>
    public static bool Says(INamedTypeSymbol aggregate) =>
        aggregate.AllInterfaces.Any(static i =>
            i is { Name: Name, Arity: 0 } && string.Equals(i.ContainingNamespace?.ToDisplayString(), Namespace, System.StringComparison.Ordinal));

    /// <summary>The change that adds it after the last base type of <paramref name="declaration" />, or null with none.</summary>
    public static TextChange? Adding(ClassDeclarationSyntax declaration, SemanticModel model)
    {
        if (declaration.BaseList is not { Types.Count: > 0 } bases)
        {
            return null;
        }

        var end = bases.Types.Last().Span.End;
        var inScope = model.LookupNamespacesAndTypes(end, name: Name)
            .Any(static s => string.Equals(s.ContainingNamespace?.ToDisplayString(), Namespace, System.StringComparison.Ordinal));
        return new TextChange(new TextSpan(end, 0), ", " + (inScope ? Name : "global::" + Namespace + "." + Name));
    }

    /// <summary>The declaration of <paramref name="aggregate" /> that carries its base list, in <paramref name="tree" />.</summary>
    public static ClassDeclarationSyntax? DeclarationIn(INamedTypeSymbol aggregate, SyntaxTree tree, System.Threading.CancellationToken cancellationToken) =>
        aggregate.DeclaringSyntaxReferences
            .Where(r => r.SyntaxTree == tree)
            .Select(r => r.GetSyntax(cancellationToken))
            .OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(static c => c.BaseList is not null);
}
