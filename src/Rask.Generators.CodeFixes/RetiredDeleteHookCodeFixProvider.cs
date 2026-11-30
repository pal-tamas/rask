using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK203 — turns an aggregate's retired <c>private void OnDelete() =&gt; Raise(new E(…))</c> into its handler of the
///     generated delete event: <c>static Task On(XDeleted e) =&gt; Dispatcher.Publish(new E(…))</c>, reading what the hook
///     read off the aggregate from the row as it was (<c>e.Was.Chips</c>, <c>e.Id</c>).
/// </summary>
/// <remarks>
///     Offered for a hook whose body only raises events. A handler that hears the published event could hear the delete
///     itself — <c>On(XDeleted)</c> — and the author may fold the two once the fix has run.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredDeleteHookCodeFixProvider))]
[Shared]
public sealed class RetiredDeleteHookCodeFixProvider : RaskCodeFixProvider<MethodDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK203"];

    protected override string Title => "Hear the delete with On(XDeleted e)";

    protected override string EquivalenceKey => "RASK203_OnDeleted";

    protected override Task<bool> CanFixAsync(CodeFixContext context, MethodDeclarationSyntax node) =>
        Task.FromResult(Raises(node).Length > 0 && (node.ExpressionBody is not null || node.Body!.Statements.All(static s => Raise(s) is not null)));

    protected override async Task<Document> FixAsync(Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(node, cancellationToken)?.ContainingType is not { } aggregate)
        {
            return document;
        }

        var published = Raises(node).Select(raised => Was(raised, aggregate, model, cancellationToken)).ToList();
        var deleted = SyntaxFactory.ParseTypeName(aggregate.Name + "Deleted");
        var on = SyntaxFactory.MethodDeclaration(SyntaxFactory.ParseTypeName("Task"), "On")
            .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.StaticKeyword)))
            .WithParameterList(SyntaxFactory.ParameterList(SyntaxFactory.SingletonSeparatedList(
                SyntaxFactory.Parameter(SyntaxFactory.Identifier("e")).WithType(deleted))));

        on = published.Count == 1
            ? on.WithExpressionBody(SyntaxFactory.ArrowExpressionClause(Publish(published[0]))).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken))
            : on.AddModifiers(SyntaxFactory.Token(SyntaxKind.AsyncKeyword))
                .WithBody(SyntaxFactory.Block(published.Select(static p => SyntaxFactory.ExpressionStatement(SyntaxFactory.AwaitExpression(Publish(p))))));

        var replacement = on.NormalizeWhitespace().WithTriviaFrom(node);
        return await ReplaceNodeAsync(document, node, replacement, cancellationToken).ConfigureAwait(false);
    }

    private static InvocationExpressionSyntax Publish(ExpressionSyntax e) =>
        SyntaxFactory.InvocationExpression(SyntaxFactory.ParseExpression("Dispatcher.Publish"),
            SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(e))));

    // The events the hook raises, in order.
    private static ExpressionSyntax[] Raises(MethodDeclarationSyntax node)
    {
        if (node.ExpressionBody is { Expression: var expression })
        {
            return Raised(expression) is { } one ? [one] : [];
        }

        return [.. node.Body?.Statements.Select(Raise).OfType<ExpressionSyntax>() ?? []];
    }

    private static ExpressionSyntax? Raise(StatementSyntax statement) =>
        statement is ExpressionStatementSyntax { Expression: var expression } ? Raised(expression) : null;

    private static ExpressionSyntax? Raised(ExpressionSyntax expression) =>
        expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Raise" }, ArgumentList.Arguments: { Count: 1 } arguments }
            ? arguments[0].Expression
            : null;

    private static bool DeclaredOn(INamedTypeSymbol aggregate, IPropertySymbol property)
    {
        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, property.ContainingType))
            {
                return true;
            }
        }

        return false;
    }

    // The aggregate's own members, read off the row as it was: Chips → e.Was.Chips, Id → e.Id.
    private static ExpressionSyntax Was(ExpressionSyntax raised, INamedTypeSymbol aggregate, SemanticModel model, CancellationToken cancellationToken)
    {
        var own = raised.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(id => id.Parent is not MemberAccessExpressionSyntax access || access.Expression == id)
            .Where(id => model.GetSymbolInfo(id, cancellationToken).Symbol is IPropertySymbol { IsStatic: false } property &&
                         DeclaredOn(aggregate, property))
            .ToList();
        return raised.ReplaceNodes(own, static (id, _) => SyntaxFactory.ParseExpression(
            string.Equals(id.Identifier.ValueText, "Id", System.StringComparison.Ordinal) ? "e.Id" : "e.Was." + id.Identifier.ValueText).WithTriviaFrom(id));
    }
}
