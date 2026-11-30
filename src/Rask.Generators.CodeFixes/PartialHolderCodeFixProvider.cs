using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK194 where what stands in the way is the class: `public partial HasMany<Chip> Chips { get; }` or
// `public partial BelongsTo<Vehicle>? Vehicle { get; }` in a class that is not partial — the generated half cannot join
// it — makes the class, and each type it is nested in, partial. Offered only when a type around the property is not
// partial; the refusal's other reasons (a setter, a static property, a target that is no aggregate) are the author's
// to settle. Fix all makes each class partial once, however many of its properties were refused.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PartialHolderCodeFixProvider))]
[Shared]
public sealed class PartialHolderCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK194";
    private const string Title = "Make the class partial";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await MakePartialAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (root is not null && PropertyAt(root, diagnostic) is { } property && PartialTypes.AnyNotPartialAround(property))
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, ct => MakePartialAsync(context.Document, [diagnostic], ct), Id + "_Partial"),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> MakePartialAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var properties = diagnostics.Select(d => PropertyAt(root, d)).OfType<PropertyDeclarationSyntax>().Distinct().ToList();
        return properties.Count == 0 ? document : document.WithSyntaxRoot(PartialTypes.AroundMarked(PartialTypes.Mark(root, properties)));
    }

    // A generator reports at the property's file and span (not a tree it can hand over), which is this document's.
    private static PropertyDeclarationSyntax? PropertyAt(SyntaxNode root, Diagnostic diagnostic) =>
        root.FullSpan.Contains(diagnostic.Location.SourceSpan)
            ? root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>()
            : null;
}
