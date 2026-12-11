using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Simplification;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK298 — a catch Rask's reads and writes never reach. An empty one is deleted, and the try with it when nothing
///     else is left of it (its statements stay where it stood); one with a body catches <c>NotFound</c> instead.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DeadCatchCodeFixProvider))]
[Shared]
public sealed class DeadCatchCodeFixProvider : RaskCodeFixProvider<CatchClauseSyntax>
{
    private const string NotFound = "global::Rask.NotFound";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK298");

    protected override string Title => "Delete the catch, or catch NotFound";

    protected override string EquivalenceKey => "RASK298_DeadCatch";

    // A body kept under NotFound would be unreachable (CS0160) when another clause of the try already catches it, or
    // a case of it after this one.
    protected override async Task<bool> CanFixAsync(CodeFixContext context, CatchClauseSyntax node)
    {
        if (IsEmpty(node) || node.Parent is not TryStatementSyntax attempt)
        {
            return true;
        }

        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        var notFound = model?.Compilation.GetTypeByMetadataName("Rask.NotFound");
        if (model is null || notFound is null)
        {
            return false;
        }

        return !attempt.Catches.Where(c => c != node && c.Declaration is not null)
            .Select(c => model.GetTypeInfo(c.Declaration!.Type, context.CancellationToken).Type)
            .Any(t => DerivesFrom(t, notFound));
    }

    protected override async Task<Document> FixAsync(Document document, CatchClauseSyntax node, CancellationToken cancellationToken)
    {
        if (!IsEmpty(node))
        {
            var type = SyntaxFactory.ParseTypeName(NotFound)
                .WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation)
                .WithTriviaFrom(node.Declaration!.Type);
            return await ReplaceNodeAsync(document, node.Declaration.Type, type, cancellationToken).ConfigureAwait(false);
        }

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || node.Parent is not TryStatementSyntax attempt)
        {
            return document;
        }

        if (attempt.Catches.Count > 1 || attempt.Finally is not null)
        {
            return document.WithSyntaxRoot(root.RemoveNode(node, SyntaxRemoveOptions.KeepExteriorTrivia)!);
        }

        // Nothing is left of the try: its statements take its place, or its block where a statement list is not.
        var statements = attempt.Block.Statements;
        if (attempt.Parent is BlockSyntax or SwitchSectionSyntax && statements.Count > 0)
        {
            var moved = statements
                .Select(static s => s.WithAdditionalAnnotations(Formatter.Annotation))
                .ToList();
            moved[0] = moved[0].WithLeadingTrivia(attempt.GetLeadingTrivia());
            return document.WithSyntaxRoot(root.ReplaceNode(attempt, moved));
        }

        return document.WithSyntaxRoot(attempt.Parent is BlockSyntax or SwitchSectionSyntax
            ? root.RemoveNode(attempt, SyntaxRemoveOptions.KeepNoTrivia)!
            : root.ReplaceNode(attempt, attempt.Block.WithTriviaFrom(attempt).WithAdditionalAnnotations(Formatter.Annotation)));
    }

    private static bool IsEmpty(CatchClauseSyntax clause) => clause.Block.Statements.Count == 0;

    private static bool DerivesFrom(ITypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
