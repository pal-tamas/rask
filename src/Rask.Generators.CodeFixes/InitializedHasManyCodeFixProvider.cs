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

// Quick-fix for RASK201 (a HasMany declared another way than `= []`). `public HasMany<Chip> Chips { get; } = new();`,
// `= new HasMany<Chip>()` and `public partial HasMany<Chip> Chips { get; }` all become
// `public HasMany<Chip> Chips { get; } = [];`, their comments kept. The analyzer reports only a bare `get;` with an
// empty creation or none, so the fix is always offered. Fix all rewrites a document's declarations in one pass.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(InitializedHasManyCodeFixProvider))]
[Shared]
public sealed class InitializedHasManyCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK201";
    private const string Title = "Declare it '{ get; } = []'";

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
            .Where(static p => p.AccessorList is not null)
            .Distinct()
            .ToList();

        return declarations.Count == 0
            ? document
            : document.WithSyntaxRoot(root.ReplaceNodes(declarations, static (_, rewritten) => Declared(rewritten)));
    }

    // `… { get; } = new();` or `partial … { get; }` → `… { get; } = [];`, its comments kept.
    private static PropertyDeclarationSyntax Declared(PropertyDeclarationSyntax declaration)
    {
        var accessors = declaration.AccessorList!;
        var trailing = declaration.Initializer is null ? accessors.CloseBraceToken.TrailingTrivia : declaration.SemicolonToken.TrailingTrivia;

        return WithoutPartial(declaration)
            .WithAccessorList(accessors.WithCloseBraceToken(accessors.CloseBraceToken.WithTrailingTrivia(SyntaxFactory.Space)))
            .WithInitializer(HasManyInitializer.Empty)
            .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken).WithTrailingTrivia(trailing));
    }

    // `partial` taken off; the comments above it move to whatever comes first after it.
    private static PropertyDeclarationSyntax WithoutPartial(PropertyDeclarationSyntax declaration)
    {
        var index = declaration.Modifiers.IndexOf(SyntaxKind.PartialKeyword);
        if (index < 0)
        {
            return declaration;
        }

        var leading = declaration.Modifiers[index].LeadingTrivia;
        var modifiers = declaration.Modifiers.RemoveAt(index);
        return index < modifiers.Count
            ? declaration.WithModifiers(modifiers.Replace(modifiers[index], modifiers[index].WithLeadingTrivia(leading)))
            : declaration.WithModifiers(modifiers).WithType(declaration.Type.WithLeadingTrivia(leading));
    }
}
