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
///     RASK238 — an aggregate that names a tenant's aggregate declares its tenant first in its body:
///     <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TenantReferenceCodeFixProvider))]
[Shared]
public sealed class TenantReferenceCodeFixProvider : CodeFixProvider
{
    // Mirrors TenantReferenceAnalyzer.TenantProperty in Rask.Batteries.Generators, which this assembly cannot reference.
    private const string TenantProperty = "Tenant";
    private const string Id = "RASK238";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } type ||
            !diagnostic.Properties.TryGetValue(TenantProperty, out var tenant) || tenant is null)
        {
            return;
        }

        var title = "Declare 'BelongsTo<" + tenant.Substring(tenant.LastIndexOfAny(['.', '+']) + 1) + "> Tenant'";
        context.RegisterCodeFix(CodeAction.Create(title, ct => AddAsync(context.Document, type, tenant, ct), Id), diagnostic);
    }

    private static async Task<Document> AddAsync(Document document, ClassDeclarationSyntax type, string tenantName, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model?.Compilation.GetTypeByMetadataName(tenantName) is not { } tenant ||
            model.Compilation.GetTypeByMetadataName("Rask.Data.BelongsTo`1") is not { } belongsTo)
        {
            return document;
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var member = "public " + belongsTo.Construct(tenant).ToMinimalDisplayString(model, type.SpanStart) + " Tenant { get; }";
        var change = ClassBody.Bodiless(type, text)
            ? ClassBody.NewBody(type, text, [member])
            : ClassBody.MembersAfterBrace(type, text, [member]);
        return document.WithText(text.WithChanges(change));
    }
}
