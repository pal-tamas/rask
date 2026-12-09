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
///     RASK325 — a unique index over one property (and the tenant) declared through the builder becomes the property's type:
///     <c>public DriverName Name</c> + <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique();</c> →
///     <c>public Unique&lt;DriverName, Tenant&gt; Name</c>, the line gone.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BuilderUniqueCodeFixProvider))]
[Shared]
public sealed class BuilderUniqueCodeFixProvider : CodeFixProvider
{
    // Mirror BuilderUniqueAnalyzer's keys in Rask.Batteries.Generators, which this assembly cannot reference.
    private const string PropertyKey = "UniqueProperty";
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
        var title = tenant is null ? "Hold the value as Unique<T>" : "Hold the value as Unique<T, " + tenant + ">";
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

        // The property is marked before the line goes, so it is found again wherever the removal moved it.
        var mark = new SyntaxAnnotation();
        var propertyRoot = await propertyDocument.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (propertyRoot?.FindNode(diagnostic.AdditionalLocations[0].SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<PropertyDeclarationSyntax>() is not { } marked)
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
        if (unit?.GetAnnotatedNodes(mark).OfType<PropertyDeclarationSyntax>().FirstOrDefault() is not { } property)
        {
            return original;
        }

        var type = property.Type;
        var nullable = type is NullableTypeSyntax;
        var inner = type is NullableTypeSyntax n ? n.ElementType : type;
        TypeSyntax wrapped = GenericName(Identifier("Unique"))
            .WithTypeArgumentList(TypeArgumentList(SeparatedList(
                tenant is null ? [inner.WithoutTrivia()] : new[] { inner.WithoutTrivia(), ParseTypeName(tenant) })));
        if (nullable)
        {
            wrapped = NullableType(wrapped);
        }

        var fixedUnit = unit.ReplaceNode(property, property.WithType(wrapped.WithTriviaFrom(type)));
        if (!fixedUnit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, StringComparison.Ordinal)) && !InValues(fixedUnit))
        {
            fixedUnit = fixedUnit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
        }

        return solution.WithDocumentSyntaxRoot(propertyDocument.Id, fixedUnit);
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
