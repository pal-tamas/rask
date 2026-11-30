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

// Quick-fix for RASK194 where what stands in the way is the declaration itself: `public partial BelongsTo<Vehicle>? Vehicle
// { get; }` — the retired form — or a reference with no setter becomes `public BelongsTo<Vehicle>? Vehicle { get; private
// set; }`, which the row's id is written back through. Offered only for a partial or setter-less auto-property; the
// refusal's other reasons (a target that is no aggregate, a column name taken) are the author's to settle. Fix all
// rewrites every one at once.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ReferenceSetterCodeFixProvider))]
[Shared]
public sealed class ReferenceSetterCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK194";
    private const string Title = "Declare the reference { get; private set; }";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await FixAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (root is not null && PropertyAt(root, diagnostic) is { } property && NeedsSetter(property))
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, ct => FixAsync(context.Document, [diagnostic], ct), Id + "_Setter"),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> FixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var properties = diagnostics.Select(d => PropertyAt(root, d)).OfType<PropertyDeclarationSyntax>().Where(NeedsSetter).Distinct().ToList();
        return properties.Count == 0 ? document : document.WithSyntaxRoot(root.ReplaceNodes(properties, static (original, _) => WithSetter(original)));
    }

    // A partial declaration, or an auto-property with a getter and no setter (or an init).
    private static bool NeedsSetter(PropertyDeclarationSyntax property) =>
        property.ExpressionBody is null &&
        property.AccessorList is { } accessors &&
        accessors.Accessors.All(static a => a.Body is null && a.ExpressionBody is null) &&
        (property.Modifiers.Any(SyntaxKind.PartialKeyword) ||
         !accessors.Accessors.Any(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration)));

    private static PropertyDeclarationSyntax WithSetter(PropertyDeclarationSyntax property)
    {
        var partial = property.Modifiers.FirstOrDefault(static m => m.IsKind(SyntaxKind.PartialKeyword));
        var modifiers = partial == default ? property.Modifiers : property.Modifiers.Remove(partial);
        var get = SyntaxFactory.AccessorDeclaration(SyntaxKind.GetAccessorDeclaration).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));
        var set = property.AccessorList!.Accessors.FirstOrDefault(static a => a.IsKind(SyntaxKind.SetAccessorDeclaration))
                  ?? SyntaxFactory.AccessorDeclaration(SyntaxKind.SetAccessorDeclaration)
                      .WithModifiers(SyntaxFactory.TokenList(SyntaxFactory.Token(SyntaxKind.PrivateKeyword)))
                      .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));

        return property
            .WithModifiers(modifiers)
            .WithAccessorList(SyntaxFactory.AccessorList(SyntaxFactory.List([get, set])).NormalizeWhitespace()
                .WithTrailingTrivia(property.AccessorList.GetTrailingTrivia()));
    }

    // A generator reports at the property's file and span (not a tree it can hand over), which is this document's.
    private static PropertyDeclarationSyntax? PropertyAt(SyntaxNode root, Diagnostic diagnostic) =>
        root.FullSpan.Contains(diagnostic.Location.SourceSpan)
            ? root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>()
            : null;
}
