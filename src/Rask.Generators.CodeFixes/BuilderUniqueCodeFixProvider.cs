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
using Microsoft.CodeAnalysis.Text;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK312 — a unique index over one property (and the tenant) declared through the builder becomes the property's type:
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

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK312"];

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
            CodeAction.Create(title, token => FixAsync(context.Document, diagnostic, tenant, token), "RASK312_Unique"),
            diagnostic);
        return Task.CompletedTask;
    }

    private static async Task<Solution> FixAsync(Document document, Diagnostic diagnostic, string? tenant, CancellationToken token)
    {
        var solution = document.Project.Solution;
        var propertyTree = diagnostic.AdditionalLocations[0].SourceTree;
        if (propertyTree is null || solution.GetDocument(propertyTree) is not { } propertyDocument)
        {
            return solution;
        }

        // The line first: it may sit in the property's own file.
        var root = await document.GetSyntaxRootAsync(token).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<ExpressionStatementSyntax>() is not { } line)
        {
            return solution;
        }

        solution = solution.WithDocumentSyntaxRoot(document.Id, root.RemoveNode(line, SyntaxRemoveOptions.KeepNoTrivia)!);
        propertyDocument = solution.GetDocument(propertyDocument.Id)!;
        var propertyRoot = await propertyDocument.GetSyntaxRootAsync(token).ConfigureAwait(false);
        // In the line's own file the removal moved the span when the property came after it: found by name there.
        var location = propertyDocument.Id == document.Id ? default : diagnostic.AdditionalLocations[0].SourceSpan;

        if (propertyRoot is not CompilationUnitSyntax unit ||
            Property(unit, location, diagnostic.Properties[PropertyKey]!) is not { } property)
        {
            return solution;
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
        if (!fixedUnit.Usings.Any(static u => u.Name?.ToString() == ValuesNamespace) && !InValues(fixedUnit))
        {
            fixedUnit = fixedUnit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
        }

        return solution.WithDocumentSyntaxRoot(propertyDocument.Id, fixedUnit);
    }

    private static PropertyDeclarationSyntax? Property(CompilationUnitSyntax unit, TextSpan at, string name) =>
        (at.IsEmpty ? null : unit.FindNode(at, getInnermostNodeForTie: true).FirstAncestorOrSelf<PropertyDeclarationSyntax>()) ??
        unit.DescendantNodes().OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.ValueText == name);

    private static bool InValues(CompilationUnitSyntax unit) =>
        unit.Members.OfType<BaseNamespaceDeclarationSyntax>().Any(static n => n.Name.ToString().StartsWith("Rask.Values", StringComparison.Ordinal));
}
