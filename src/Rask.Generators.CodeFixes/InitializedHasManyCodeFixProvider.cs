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

// Quick-fix for RASK201 (a HasMany started by hand). `public HasMany<Chip> Chips { get; } = new();` becomes
// `public partial HasMany<Chip> Chips { get; }`, which Rask completes with the same `= new()`, and the class — with
// every type it is nested in — is made partial. The analyzer reports only the shape the generated half writes again
// (a bare `get;` and an empty `new()`, `new HasMany<X>()` or `[]`), so the fix is always offered. Fix all rewrites a
// document's declarations in one pass, so a class holding several is made partial once.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(InitializedHasManyCodeFixProvider))]
[Shared]
public sealed class InitializedHasManyCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK201";
    private const string Title = "Declare it partial and let Rask start it";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await DeclareAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => DeclareAsync(context.Document, [diagnostic], ct), Id),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> DeclareAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var declarations = diagnostics
            .Select(d => root.FindNode(d.Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>())
            .OfType<PropertyDeclarationSyntax>()
            .Where(static p => p.Initializer is not null)
            .Distinct()
            .ToList();
        if (declarations.Count == 0)
        {
            return document;
        }

        var updated = root.ReplaceNodes(declarations, static (_, rewritten) => Partial(rewritten));
        return document.WithSyntaxRoot(PartialTypes.AroundMarked(updated));
    }

    // `public HasMany<Chip> Chips { get; } = new();` → `public partial HasMany<Chip> Chips { get; }`, its comments kept.
    private static PropertyDeclarationSyntax Partial(PropertyDeclarationSyntax declaration)
    {
        var accessors = declaration.AccessorList!;
        var trailing = declaration.SemicolonToken.TrailingTrivia;

        // The first modifier keeps the comments above the property; with none, `partial` takes them from the type.
        var (modifiers, type) = declaration.Modifiers.Count > 0
            ? (PartialTypes.WithPartial(declaration.Modifiers), declaration.Type)
            : (SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PartialKeyword)
                    .WithLeadingTrivia(declaration.Type.GetLeadingTrivia()).WithTrailingTrivia(SyntaxFactory.Space)),
                declaration.Type.WithLeadingTrivia());

        return declaration
            .WithModifiers(modifiers)
            .WithType(type)
            .WithInitializer(null)
            .WithSemicolonToken(default)
            .WithAccessorList(accessors.WithCloseBraceToken(accessors.CloseBraceToken.WithTrailingTrivia(trailing)))
            .WithAdditionalAnnotations(PartialTypes.Member);
    }
}
