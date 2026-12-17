using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK238 — an aggregate that names a tenant's aggregate gets <c>IBelongsTo&lt;TTenant&gt;</c> after its last base
///     type: <c>Distribution : Aggregate&lt;DistributionId&gt;</c> → <c>Distribution : Aggregate&lt;DistributionId&gt;,
///     IBelongsTo&lt;Tenant&gt;</c>. RASK375 — an aggregate that keeps a tenant key — gets the same, naming the app's one tenant.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TenantReferenceCodeFixProvider))]
[Shared]
public sealed class TenantReferenceCodeFixProvider : CodeFixProvider
{
    // Mirrors TenantReferenceAnalyzer.TenantProperty in Rask.Batteries.Generators, which this assembly cannot reference.
    private const string TenantProperty = "Tenant";
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK238", "RASK375"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { BaseList.Types.Count: > 0 } type ||
            !diagnostic.Properties.TryGetValue(TenantProperty, out var tenant) || tenant is null)
        {
            return;
        }

        var title = "Add IBelongsTo<" + tenant.Substring(tenant.LastIndexOfAny(['.', '+']) + 1) + ">";
        context.RegisterCodeFix(CodeAction.Create(title, ct => AddAsync(context.Document, type, tenant, ct), diagnostic.Id), diagnostic);
    }

    private static async Task<Document> AddAsync(Document document, ClassDeclarationSyntax type, string tenantName, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.Compilation.GetTypeByMetadataName(tenantName) is not { } tenant ||
            model.Compilation.GetTypeByMetadataName("Rask.Data.IBelongsTo`1") is not { } belongsTo)
        {
            return document;
        }

        var end = type.BaseList!.Types.Last().Span.End;
        var marker = belongsTo.Construct(tenant).ToMinimalDisplayString(model, end);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        return document.WithText(text.WithChanges(new TextChange(new TextSpan(end, 0), ", " + marker)));
    }
}
