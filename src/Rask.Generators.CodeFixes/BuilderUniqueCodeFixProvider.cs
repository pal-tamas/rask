using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Text;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK325 — a unique index over one property (and the tenant) declared through the builder becomes what the property's
///     value object says of itself: <c>record DriverName(string Value) : Text(Value)</c> +
///     <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique();</c> → <c>record DriverName(string Value) : Text(Value),
///     Unique&lt;Tenant&gt;</c>, the line gone.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BuilderUniqueCodeFixProvider))]
[Shared]
public sealed class BuilderUniqueCodeFixProvider : CodeFixProvider
{
    // Mirror BuilderUniqueAnalyzer's keys in Rask.Batteries.Generators, which this assembly cannot reference.
    private const string PropertyKey = "UniqueValue";
    private const string MarkerKey = "UniqueMarker";
    private const string ValuesNamespace = "Rask.Values";
    private const string EquivalenceKey = "RASK325_Unique";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK325"];

    // Fix All in a document, a project or the solution — what `dotnet format` applies in bulk: every line goes, every value
    // object is marked once, each file gets its `using Rask.Values;` once.
    public override FixAllProvider GetFixAllProvider() => FixAll.Instance;

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!Fixable(diagnostic))
        {
            return Task.CompletedTask;
        }

        diagnostic.Properties.TryGetValue(PropertyKey, out var value);
        var title = "Say " + diagnostic.Properties[MarkerKey] + " on " + value;
        context.RegisterCodeFix(
            CodeAction.Create(title, token => FixAsync(context.Document.Project.Solution, [diagnostic], token), EquivalenceKey),
            diagnostic);
        return Task.CompletedTask;
    }

    private static bool Fixable(Diagnostic diagnostic) =>
        diagnostic.Properties.ContainsKey(PropertyKey) && diagnostic.Properties.TryGetValue(MarkerKey, out var marker) && marker is { Length: > 0 } &&
        diagnostic.AdditionalLocations.Count > 0 && diagnostic.Location.SourceTree is not null && diagnostic.AdditionalLocations[0].SourceTree is not null;

    // Every diagnostic's line removed and its value object marked, each document edited once from its own original tree.
    private static async Task<Solution> FixAsync(Solution solution, IReadOnlyList<Diagnostic> diagnostics, CancellationToken token)
    {
        var lines = new Dictionary<DocumentId, List<TextSpan>>();
        var marks = new Dictionary<DocumentId, Dictionary<TextSpan, string>>();
        foreach (var diagnostic in diagnostics.Where(Fixable))
        {
            if (solution.GetDocument(diagnostic.Location.SourceTree) is not { } lineDocument ||
                solution.GetDocument(diagnostic.AdditionalLocations[0].SourceTree) is not { } valueDocument)
            {
                continue;
            }

            Add(lines, lineDocument.Id, diagnostic.Location.SourceSpan);
            if (!marks.TryGetValue(valueDocument.Id, out var marked))
            {
                marks[valueDocument.Id] = marked = new Dictionary<TextSpan, string>();
            }

            marked[diagnostic.AdditionalLocations[0].SourceSpan] = diagnostic.Properties[MarkerKey]!;
        }

        var changed = solution;
        foreach (var id in lines.Keys.Union(marks.Keys))
        {
            var editor = await DocumentEditor.CreateAsync(solution.GetDocument(id)!, token).ConfigureAwait(false);
            var root = editor.OriginalRoot;
            foreach (var line in (lines.TryGetValue(id, out var spans) ? spans : []).Select(span => Line(root.FindNode(span, getInnermostNodeForTie: true)))
                         .OfType<SyntaxNode>().Distinct())
            {
                editor.RemoveNode(line, SyntaxRemoveOptions.KeepNoTrivia);
            }

            var anyMarked = false;
            foreach (var mark in marks.TryGetValue(id, out var marked) ? marked : new Dictionary<TextSpan, string>())
            {
                var marker = mark.Value;
                if (root.FindNode(mark.Key, getInnermostNodeForTie: true).FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } declaration)
                {
                    editor.ReplaceNode(declaration, (current, _) => Marked((TypeDeclarationSyntax)current, ParseTypeName(marker)));
                    anyMarked = true;
                }
            }

            if (editor.GetChangedRoot() is not CompilationUnitSyntax unit)
            {
                continue;
            }

            if (anyMarked && !unit.Usings.Any(static u => string.Equals(u.Name?.ToString(), ValuesNamespace, StringComparison.Ordinal)) && !InValues(unit))
            {
                unit = unit.AddUsings(UsingDirective(ParseName(ValuesNamespace)).WithTrailingTrivia(ElasticCarriageReturnLineFeed));
            }

            changed = changed.WithDocumentSyntaxRoot(id, unit);
        }

        return changed;
    }

    private static void Add(Dictionary<DocumentId, List<TextSpan>> lines, DocumentId id, TextSpan span)
    {
        if (!lines.TryGetValue(id, out var spans))
        {
            lines[id] = spans = [];
        }

        spans.Add(span);
    }

    // The declaration with the marker last among its bases: `: Text(Value), Unique<Tenant>`, the line's end kept after it.
    private static TypeDeclarationSyntax Marked(TypeDeclarationSyntax declaration, TypeSyntax marker)
    {
        if (declaration.BaseList?.Types.Any(t => string.Equals(t.Type.ToString(), marker.ToString(), StringComparison.Ordinal)) == true)
        {
            return declaration;
        }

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

    // Fix All: the diagnostics of the scope — a document, a project, the solution — fixed in one pass.
    private sealed class FixAll : FixAllProvider
    {
        public static readonly FixAll Instance = new();

        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            var diagnostics = new List<Diagnostic>();
            foreach (var project in Projects(fixAllContext))
            {
                if (fixAllContext.Scope == FixAllScope.Document && fixAllContext.Document is { } document)
                {
                    diagnostics.AddRange(await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false));
                    continue;
                }

                diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(project).ConfigureAwait(false));
            }

            var solution = fixAllContext.Solution;
            return diagnostics.Count == 0
                ? null
                : CodeAction.Create("Say Unique on every value object", token => FixAsync(solution, diagnostics, token), EquivalenceKey);
        }

        private static IEnumerable<Project> Projects(FixAllContext context) => context.Scope == FixAllScope.Solution
            ? context.Solution.Projects
            : [context.Project];
    }
}
