using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Simplification;

namespace Rask.Generators.CodeFixes;

// The refusal classes RASK373's fix reads and deletes: what one says, whether the solution only ever creates it, and
// the ones the rewrites left unused.
internal static class RefusalClasses
{
    /// <summary>
    ///     Whether every use of <paramref name="refusal" /> across the solution creates it, names it (<c>nameof</c>) or
    ///     points at it from a documentation comment — none asks the type at run time (<c>catch</c>, <c>typeof</c>,
    ///     <c>Assert.Throws&lt;X&gt;</c>, <c>is X</c>), which a <c>Conflict.When</c> would no longer throw.
    /// </summary>
    public static async Task<bool> IsOnlyCreatedAsync(INamedTypeSymbol refusal, Solution solution, CancellationToken cancellationToken)
    {
        foreach (var referenced in await SymbolFinder.FindReferencesAsync(refusal, solution, cancellationToken).ConfigureAwait(false))
        {
            foreach (var location in referenced.Locations.Where(static l => !l.IsImplicit))
            {
                var root = await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
                if (root is null || !IsCreationOrMention(root.FindNode(location.Location.SourceSpan, findInsideTrivia: true, getInnermostNodeForTie: true)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    ///     What the class says, written to be said anywhere: a literal as it is, a static member through its type, which the
    ///     simplifier shortens where the throw is.
    /// </summary>
    public static async Task<ExpressionSyntax?> SentenceAsync(Document declaring, SyntaxReference declared, CancellationToken cancellationToken)
    {
        if (await declared.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not ClassDeclarationSyntax declaration ||
            declaration.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(static p => string.Equals(p.Identifier.ValueText, "Sentence", StringComparison.Ordinal))
                is not { ExpressionBody.Expression: { } sentence })
        {
            return null;
        }

        if (sentence.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return sentence.WithoutTrivia();
        }

        var model = await declaring.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetSymbolInfo(sentence, cancellationToken).Symbol is not { IsStatic: true } member ||
            member is not (IFieldSymbol or IPropertySymbol))
        {
            return null;
        }

        var generator = SyntaxGenerator.GetGenerator(declaring);
        var type = generator.TypeExpression(member.ContainingType).WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);
        return ((ExpressionSyntax)generator.MemberAccessExpression(type, member.Name)).WithAdditionalAnnotations(Simplifier.Annotation);
    }

    /// <summary>
    ///     Deletes each class nothing in <paramref name="solution" /> uses any more, and a file left with no type.
    /// </summary>
    public static async Task<Solution> DeleteUnusedAsync(
        Solution solution, IEnumerable<(INamedTypeSymbol Refusal, DocumentId Document)> refusals, CancellationToken cancellationToken)
    {
        var unused = new List<SyntaxReference>();
        foreach (var (refusal, document) in refusals)
        {
            if (solution.GetDocument(document)?.Project is not { } project ||
                await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation ||
                compilation.GetTypeByMetadataName(MetadataName(refusal)) is not { DeclaringSyntaxReferences.Length: 1 } now)
            {
                continue;
            }

            var references = await SymbolFinder.FindReferencesAsync(now, solution, cancellationToken).ConfigureAwait(false);
            if (!references.SelectMany(static r => r.Locations).Any())
            {
                unused.Add(now.DeclaringSyntaxReferences[0]);
            }
        }

        var changed = solution;
        var emptied = new HashSet<string>(StringComparer.Ordinal);
        foreach (var inTree in unused.GroupBy(static r => r.SyntaxTree))
        {
            if (solution.GetDocumentId(inTree.Key) is not { } id)
            {
                continue;
            }

            var root = await inTree.Key.GetRootAsync(cancellationToken).ConfigureAwait(false);
            var nodes = new List<SyntaxNode>();
            foreach (var reference in inTree)
            {
                var node = await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false);
                nodes.Add(node);
                if (node.FirstAncestorOrSelf<BaseNamespaceDeclarationSyntax>() is { } space)
                {
                    emptied.Add(space.Name.ToString());
                }
            }

            var left = root.RemoveNodes(nodes, SyntaxRemoveOptions.KeepNoTrivia)!;
            changed = left is CompilationUnitSyntax unit && HoldsNothing(unit)
                ? changed.RemoveDocument(id)
                : changed.WithDocumentSyntaxRoot(id, left);
        }

        return await WithoutDanglingUsingsAsync(changed, emptied, cancellationToken).ConfigureAwait(false);
    }

    // A `using Land.Refusals;` whose namespace held only the classes just deleted would no longer compile: it goes too.
    private static async Task<Solution> WithoutDanglingUsingsAsync(Solution solution, HashSet<string> spaces, CancellationToken cancellationToken)
    {
        var changed = solution;
        foreach (var project in solution.Projects)
        {
            if (spaces.Count == 0 || await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }

            var gone = new HashSet<string>(spaces.Where(space => !Exists(compilation.GlobalNamespace, space)), StringComparer.Ordinal);
            if (gone.Count == 0)
            {
                continue;
            }

            foreach (var document in project.Documents)
            {
                if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
                {
                    continue;
                }

                var dangling = root.DescendantNodes()
                    .OfType<UsingDirectiveSyntax>()
                    .Where(u => u.Alias is null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name is { } name && gone.Contains(name.ToString()))
                    .ToList();
                if (dangling.Count > 0)
                {
                    changed = changed.WithDocumentSyntaxRoot(document.Id, root.RemoveNodes(dangling, SyntaxRemoveOptions.KeepNoTrivia)!);
                }
            }
        }

        return changed;
    }

    private static bool Exists(INamespaceSymbol global, string space)
    {
        var at = global;
        foreach (var part in space.Split('.'))
        {
            if (at.GetNamespaceMembers().FirstOrDefault(n => string.Equals(n.Name, part, StringComparison.Ordinal)) is not { } inner)
            {
                return false;
            }

            at = inner;
        }

        return true;
    }

    // `new X()` (or `new Ns.X()`), `nameof(X)`, a cref.
    private static bool IsCreationOrMention(SyntaxNode node)
    {
        if (node.AncestorsAndSelf(ascendOutOfTrivia: false).Any(static n => n is CrefSyntax or DocumentationCommentTriviaSyntax))
        {
            return true;
        }

        while (node.Parent is QualifiedNameSyntax qualified && qualified.Right == node)
        {
            node = qualified;
        }

        return node.Parent switch
        {
            ObjectCreationExpressionSyntax created => created.Type == node,
            ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } } => true,
            _ => false,
        };
    }

    private static bool HoldsNothing(CompilationUnitSyntax unit) =>
        unit.AttributeLists.Count == 0 && unit.Members.All(HoldsNothing);

    private static bool HoldsNothing(MemberDeclarationSyntax member) =>
        member is BaseNamespaceDeclarationSyntax space && space.Members.All(HoldsNothing);

    private static string MetadataName(INamedTypeSymbol type) =>
        type.ContainingNamespace is { IsGlobalNamespace: false } space
            ? space.ToDisplayString() + "." + type.MetadataName
            : type.MetadataName;
}
