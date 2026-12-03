using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     Turns the generated <c>Product.MayMark</c> — gone now, so CS0117 — into <c>await
///     Current.IsAuthorized&lt;Product&gt;(nameof(Product.Mark))</c>: the write's whole <c>[Authorize]</c> asked, its
///     policy included, as the write itself asks it.
/// </summary>
/// <remarks>
///     Offered where an <c>await</c> can be written — inside an async method, lambda or local function. A <c>MayX</c> read
///     while markup is drawn becomes <c>Authorize&lt;Product&gt;(nameof(Product.Mark))[…]</c> around what it showed, by
///     hand, since that changes the markup's shape. The write is named by <c>nameof</c> where its method can be seen there,
///     and by its name otherwise — a private factory, the generated <c>Delete</c>.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MayToIsAuthorizedCodeFixProvider))]
[Shared]
public sealed class MayToIsAuthorizedCodeFixProvider : CodeFixProvider
{
    private const string Id = "CS0117";
    private const string AggregateBase = "Aggregate";
    private const string Title = "Ask the write's whole [Authorize] with Current.IsAuthorized";
    private const string May = "May";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await AskAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics.Where(d =>
                     Read(root, d) is { } read && Awaitable(read) && IsAggregate(model.GetTypeInfo(read.Expression, context.CancellationToken).Type)))
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => AskAsync(context.Document, [diagnostic], ct), Id),
                diagnostic);
        }
    }

    private static async Task<Document> AskAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return document;
        }

        var reads = diagnostics.Select(d => Read(root, d)).OfType<MemberAccessExpressionSyntax>().Where(Awaitable).Distinct().ToList();
        var edited = root.ReplaceNodes(reads, (original, _) => Asked(original, model, cancellationToken).WithTriviaFrom(original));
        return document.WithSyntaxRoot(edited);
    }

    // `Product.MayMark` where the diagnostic is.
    private static MemberAccessExpressionSyntax? Read(SyntaxNode root, Diagnostic diagnostic)
    {
        var access = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
            .FirstAncestorOrSelf<MemberAccessExpressionSyntax>();
        var name = access?.Name.Identifier.ValueText;
        return name is { Length: > 3 } && name.StartsWith(May, StringComparison.Ordinal) ? access : null;
    }

    // A type deriving from Rask.Data's Aggregate<…>: the generated May… was one of its writes' answers.
    private static bool IsAggregate(ITypeSymbol? type)
    {
        for (var at = type?.BaseType; at is not null; at = at.BaseType)
        {
            if (string.Equals(at.Name, AggregateBase, StringComparison.Ordinal) &&
                string.Equals(at.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // Inside something async, where `await` is written.
    private static bool Awaitable(SyntaxNode node) =>
        node.Ancestors().FirstOrDefault(static a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MethodDeclarationSyntax) switch
        {
            AnonymousFunctionExpressionSyntax function => function.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
            LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.AsyncKeyword),
            MethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.AsyncKeyword),
            _ => false,
        };

    // `await Current.IsAuthorized<Product>(nameof(Product.Mark))`.
    private static ExpressionSyntax Asked(MemberAccessExpressionSyntax read, SemanticModel model, CancellationToken cancellationToken)
    {
        var write = read.Name.Identifier.ValueText.Substring(May.Length);
        var aggregate = read.Expression.WithoutTrivia();
        var seen = model.GetTypeInfo(read.Expression, cancellationToken).Type is { } type &&
                   model.LookupSymbols(read.SpanStart, type, write)
                       .Any(s => s is IMethodSymbol && SymbolEqualityComparer.Default.Equals(s.ContainingType, type));
        var name = seen
            ? SyntaxFactory.ParseExpression("nameof(" + aggregate + "." + write + ")")
            : SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(write));

        return SyntaxFactory.ParseExpression("await Current.IsAuthorized<" + aggregate + ">(" + name + ")");
    }
}
