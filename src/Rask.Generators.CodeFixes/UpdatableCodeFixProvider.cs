using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK137 — an aggregate's public <c>Update(…)</c> without <c>IUpdatable</c>: the fix adds <c>IUpdatable</c>, and
///     <c>X.Update(id, version, …)</c> is generated.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UpdatableCodeFixProvider))]
[Shared]
public sealed class UpdatableCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK137";
    private const string Title = "Add IUpdatable";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } method)
        {
            return;
        }

        context.RegisterCodeFix(CodeAction.Create(Title, ct => AddAsync(context.Document, method, ct), Id), diagnostic);
    }

    private static async Task<Document> AddAsync(Document document, MethodDeclarationSyntax method, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(method, cancellationToken)?.ContainingType is not { } aggregate ||
            UpdatableMarker.Says(aggregate) ||
            UpdatableMarker.DeclarationIn(aggregate, method.SyntaxTree, cancellationToken) is not { } declaration ||
            UpdatableMarker.Adding(declaration, model) is not { } change)
        {
            return document;
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        return document.WithText(text.WithChanges(change));
    }
}
