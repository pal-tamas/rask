using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK239 (an entity's Id written by hand where Rask gives the key at construction): delete the assignment.
// `new() { Id = OrderId.Create(), Name = n }` → `new() { Name = n }`; an initializer that held only the key goes —
// `new Line { Id = Uuid.Create() }` → `new Line()`; `Id = Guid.NewGuid();` in a body is removed as a statement. An
// assignment in any other position (an expression body, an argument) has a value to keep, so the fix is withheld.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(HandWrittenKeyCodeFixProvider))]
[Shared]
public sealed class HandWrittenKeyCodeFixProvider : RaskCodeFixProvider<AssignmentExpressionSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK239"];

    protected override string Title => "Delete the key: Rask gives it where the entity is constructed";

    protected override string EquivalenceKey => "RASK239_DeleteKey";

    protected override Task<bool> CanFixAsync(CodeFixContext context, AssignmentExpressionSyntax node) =>
        Task.FromResult(node.Parent is InitializerExpressionSyntax or ExpressionStatementSyntax { Parent: BlockSyntax });

    protected override async Task<Document> FixAsync(
        Document document, AssignmentExpressionSyntax node, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var updated = node.Parent switch
        {
            InitializerExpressionSyntax { Expressions.Count: 1, Parent: BaseObjectCreationExpressionSyntax creation } =>
                root.ReplaceNode(creation, WithoutInitializer(creation)),
            InitializerExpressionSyntax => root.RemoveNode(node, SyntaxRemoveOptions.KeepNoTrivia),
            ExpressionStatementSyntax statement => root.RemoveNode(statement, SyntaxRemoveOptions.KeepNoTrivia),
            _ => root,
        };
        return updated is null ? document : document.WithSyntaxRoot(updated);
    }

    // The creation with no initializer left: `new()` keeps its argument list, `new Line { … }` gains one.
    private static BaseObjectCreationExpressionSyntax WithoutInitializer(BaseObjectCreationExpressionSyntax creation)
    {
        var trailing = creation.Initializer!.GetTrailingTrivia();
        return creation switch
        {
            ObjectCreationExpressionSyntax named => named
                .WithInitializer(null)
                .WithType(named.Type.WithoutTrailingTrivia())
                .WithArgumentList((named.ArgumentList ?? SyntaxFactory.ArgumentList()).WithoutTrailingTrivia())
                .WithTrailingTrivia(trailing),
            ImplicitObjectCreationExpressionSyntax implicitly => implicitly
                .WithInitializer(null)
                .WithArgumentList(implicitly.ArgumentList.WithoutTrailingTrivia())
                .WithTrailingTrivia(trailing),
            _ => creation,
        };
    }
}
