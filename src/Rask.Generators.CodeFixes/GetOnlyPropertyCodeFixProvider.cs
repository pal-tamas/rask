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

// Quick-fix for RASK166: `public string Plate { get; private set; }` that only the constructors set becomes
// `public string Plate { get; }`. Fix all converts every one in the document, project or solution at once.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(GetOnlyPropertyCodeFixProvider))]
[Shared]
public sealed class GetOnlyPropertyCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK166";
    private const string Title = "Declare it { get; }";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await FixAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics.Where(d => SetterAt(root, d) is not null))
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => FixAsync(context.Document, [diagnostic], ct), Id),
                diagnostic);
        }
    }

    private static async Task<Document> FixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var setters = diagnostics.Select(d => SetterAt(root, d)).OfType<AccessorDeclarationSyntax>().Distinct().ToList();
        return setters.Count == 0 ? document : document.WithSyntaxRoot(root.RemoveNodes(setters, SyntaxRemoveOptions.KeepNoTrivia)!);
    }

    // The `private set;` the diagnostic is reported on.
    private static AccessorDeclarationSyntax? SetterAt(SyntaxNode root, Diagnostic diagnostic) =>
        root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<AccessorDeclarationSyntax>() is { } accessor &&
        accessor.IsKind(SyntaxKind.SetAccessorDeclaration)
            ? accessor
            : null;
}
