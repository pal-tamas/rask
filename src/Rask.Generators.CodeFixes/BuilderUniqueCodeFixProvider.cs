using System.Collections.Immutable;
using System;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK325 — a unique index over one property (and the tenant) declared through the builder becomes what the property's
///     value object says of itself: <c>record DriverName(string Value) : Text(Value)</c> +
///     <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique();</c> → <c>record DriverName(string Value) : Text(Value),
///     IUnique&lt;Tenant&gt;</c>, the line gone.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BuilderUniqueCodeFixProvider))]
[Shared]
public sealed class BuilderUniqueCodeFixProvider : CodeFixProvider
{
    // Mirror BuilderUniqueAnalyzer's keys in Rask.Batteries.Generators, which this assembly cannot reference.
    private const string PropertyKey = "UniqueValue";
    private const string TenantKey = "UniqueTenant";
    private const string ValuesNamespace = "Rask.Values";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK325"];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.ContainsKey(PropertyKey) || diagnostic.AdditionalLocations.Count == 0)
        {
            return Task.CompletedTask;
        }

        diagnostic.Properties.TryGetValue(TenantKey, out var tenant);
        diagnostic.Properties.TryGetValue(PropertyKey, out var value);
        var title = "Say " + (tenant is null ? "IUnique" : "IUnique<" + tenant + ">") + " on " + value;
        context.RegisterCodeFix(
            CodeAction.Create(title, token => FixAsync(context.Document, diagnostic, tenant, token), "RASK325_Unique"),
            diagnostic);
        return Task.CompletedTask;
    }

    private static async Task<Solution> FixAsync(Document document, Diagnostic diagnostic, string? tenant, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var original = solution;
        var propertyTree = diagnostic.AdditionalLocations[0].SourceTree;
        if (propertyTree is null || solution.GetDocument(propertyTree) is not { } propertyDocument)
        {
            return solution;
        }

        // The value object is marked before the line goes, so it is found again wherever the removal moved it.
        var mark = new SyntaxAnnotation();
        var propertyRoot = await propertyDocument.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (propertyRoot?.FindNode(diagnostic.AdditionalLocations[0].SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } marked)
        {
            return solution;
        }

        solution = solution.WithDocumentSyntaxRoot(propertyDocument.Id, propertyRoot.ReplaceNode(marked, marked.WithAdditionalAnnotations(mark)));
        document = solution.GetDocument(document.Id)!;
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not { } call || Line(call) is not { } line)
        {
            return original;
        }

        solution = solution.WithDocumentSyntaxRoot(document.Id, root.RemoveNode(line, SyntaxRemoveOptions.KeepNoTrivia)!);
        var unit = (CompilationUnitSyntax?)await solution.GetDocument(propertyDocument.Id)!.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (unit?.GetAnnotatedNodes(mark).OfType<TypeDeclarationSyntax>().FirstOrDefault() is not { } declaration)
        {
            return original;
        }

        TypeSyntax marker = tenant is null
            ? IdentifierName("IUnique")
            : GenericName(Identifier("IUnique")).WithTypeArgumentList(TypeArgumentList(SingletonSeparatedList(ParseTypeName(tenant))));
        var fixedUnit = unit.ReplaceNode(declaration, Marked(declaration, marker));
        if (!fixedUnit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, StringComparison.Ordinal)) && !InValues(fixedUnit))
        {
            fixedUnit = fixedUnit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
        }

        return solution.WithDocumentSyntaxRoot(propertyDocument.Id, fixedUnit);
    }

    // The declaration with the marker last among its bases: `: Text(Value), IUnique<Tenant>`, the line's end kept after it.
    private static TypeDeclarationSyntax Marked(TypeDeclarationSyntax declaration, TypeSyntax marker)
    {
        if (declaration.BaseList is not { Types.Count: > 0 } bases)
        {
            return (TypeDeclarationSyntax)declaration.AddBaseListTypes(SimpleBaseType(marker));
        }

        var last = bases.Types[bases.Types.Count - 1];
        var types = bases.Types.Replace(last, last.WithoutTrailingTrivia())
            .Add(SimpleBaseType(marker.WithLeadingTrivia(Space)).WithTrailingTrivia(last.GetTrailingTrivia()));
        return declaration.WithBaseList(bases.WithTypes(types));
    }

    // What goes with the index: its statement, or a Configure that is nothing but it (`=> b.HasIndex(…).IsUnique();`).
    private static SyntaxNode? Line(SyntaxNode call)
    {
        var top = call.FirstAncestorOrSelf<InvocationExpressionSyntax>() as ExpressionSyntax;
        while (top?.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax)
        {
            top = (ExpressionSyntax)top.Parent;
        }

        return top?.Parent switch
        {
            ExpressionStatementSyntax statement => statement,
            ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax method } => method,
            _ => null,
        };
    }

    private static bool InValues(CompilationUnitSyntax unit) =>
        unit.Members.OfType<BaseNamespaceDeclarationSyntax>().Any(static n => n.Name.ToString().StartsWith("Rask.Values", StringComparison.Ordinal));
}
