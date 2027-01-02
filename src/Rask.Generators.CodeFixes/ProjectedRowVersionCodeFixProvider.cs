using System.Collections.Generic;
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
using Microsoft.CodeAnalysis.FindSymbols;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK378: a page's write keyed by a row its query projects with no version —
// `public sealed record DriverRow(int Id, string Name);` built `new DriverRow(d.Id, d.Name)` in a `Select` — gets the version
// carried through: `DriverRow(int Id, RowVersion Version, string Name)` and `new DriverRow(d.Id, d.Version, d.Name)`, with
// `using Rask.Values;` where it does not bind. Offered when the analyzer found it fixable (one aggregate read, a positional
// record built positionally) and every `new DriverRow(…)` in the solution is one of the projections it found — another
// would no longer compile, and is the author's to write.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ProjectedRowVersionCodeFixProvider))]
[Shared]
public sealed class ProjectedRowVersionCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK378";

    // ProjectedRowWriteAnalyzer.FixableProperty; this assembly cannot reference the analyzer's.
    private const string FixableProperty = "Fixable";

    private const string RowVersion = "Rask.Values.RowVersion";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.ContainsKey(FixableProperty) || diagnostic.AdditionalLocations.Count == 0)
        {
            return;
        }

        var solution = context.Document.Project.Solution;
        if (await PlanAsync(solution, diagnostic.AdditionalLocations, context.CancellationToken).ConfigureAwait(false) is not { } plan)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                $"Carry Version in {plan.Record.Identifier.ValueText}",
                ct => ApplyAsync(solution, plan, ct),
                Id + "_Version"),
            diagnostic);
    }

    private static async Task<Plan?> PlanAsync(Solution solution, IReadOnlyList<Location> projected, CancellationToken cancellationToken)
    {
        var creations = new List<(DocumentId Document, ObjectCreationExpressionSyntax Creation, string Source)>();
        IMethodSymbol? constructor = null;
        foreach (var location in projected)
        {
            if (location.SourceTree is not { } tree || solution.GetDocumentId(tree) is not { } documentId ||
                (await tree.GetRootAsync(cancellationToken).ConfigureAwait(false)).FindNode(location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<ObjectCreationExpressionSyntax>() is not { } creation ||
                creation.FirstAncestorOrSelf<LambdaExpressionSyntax>() is not { } selector || Parameter(selector) is not { } source ||
                await solution.GetDocument(documentId)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model ||
                model.GetSymbolInfo(creation, cancellationToken).Symbol is not IMethodSymbol made ||
                (constructor is not null && !SymbolEqualityComparer.Default.Equals(constructor, made)))
            {
                return null;
            }

            constructor = made;
            creations.Add((documentId, creation, source));
        }

        if (constructor?.DeclaringSyntaxReferences.FirstOrDefault() is not { } declaration ||
            await declaration.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not RecordDeclarationSyntax { ParameterList: { } parameters } record ||
            solution.GetDocumentId(record.SyntaxTree) is not { } declared)
        {
            return null;
        }

        // Every `new Row(…)` must be one of the projections: another one would lose an argument.
        var references = await SymbolFinder.FindReferencesAsync(constructor, solution, cancellationToken).ConfigureAwait(false);
        if (references.SelectMany(static r => r.Locations).Any(at =>
                !creations.Any(c => c.Creation.SyntaxTree == at.Location.SourceTree && c.Creation.Span.Contains(at.Location.SourceSpan))))
        {
            return null;
        }

        var id = parameters.Parameters.IndexOf(static p => string.Equals(p.Identifier.ValueText, "Id", System.StringComparison.Ordinal));
        var index = id < 0 ? parameters.Parameters.Count : id + 1;
        var declaredModel = await solution.GetDocument(declared)!.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var binds = declaredModel is not null && UsingDirectives.Binds(declaredModel, record.SpanStart, "RowVersion", RowVersion);
        return new Plan(declared, record, index, binds, creations);
    }

    private static string? Parameter(LambdaExpressionSyntax lambda) => lambda switch
    {
        SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized =>
            parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
        _ => null,
    };

    private static async Task<Solution> ApplyAsync(Solution solution, Plan plan, CancellationToken cancellationToken)
    {
        var documents = plan.Creations.Select(static c => c.Document).Append(plan.Declared).Distinct();
        foreach (var documentId in documents)
        {
            var root = (await solution.GetDocument(documentId)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
            var mine = plan.Creations.Where(c => c.Document == documentId).ToList();
            var record = documentId == plan.Declared ? plan.Record : null;
            var nodes = mine.Select(static c => (SyntaxNode)c.Creation).ToList();
            if (record is not null)
            {
                nodes.Add(record);
            }

            var tracked = root.TrackNodes(nodes);

            foreach (var (_, creation, source) in mine)
            {
                var current = tracked.GetCurrentNode(creation)!;
                var argument = SyntaxFactory.Argument(SyntaxFactory.ParseExpression(source + ".Version"));
                var arguments = current.ArgumentList!.Arguments;
                tracked = tracked.ReplaceNode(current, current.WithArgumentList(current.ArgumentList.WithArguments(Inserted(arguments, plan.Index, argument))));
            }

            if (record is not null)
            {
                var current = tracked.GetCurrentNode(record)!;
                var parameter = SyntaxFactory.Parameter(SyntaxFactory.Identifier("Version"))
                    .WithType(SyntaxFactory.ParseTypeName("RowVersion").WithTrailingTrivia(SyntaxFactory.Space));
                var list = current.ParameterList!;
                tracked = tracked.ReplaceNode(current, current.WithParameterList(list.WithParameters(Inserted(list.Parameters, plan.Index, parameter))));
                if (!plan.Binds && tracked is CompilationUnitSyntax unit)
                {
                    tracked = UsingDirectives.With(unit, "Rask.Values");
                }
            }

            solution = solution.WithDocumentSyntaxRoot(documentId, tracked);
        }

        return solution;
    }

    // `node` at `index`, laid out as its neighbours are: the separator before it, and the line break or space before it.
    private static SeparatedSyntaxList<T> Inserted<T>(SeparatedSyntaxList<T> list, int index, T node)
        where T : SyntaxNode
    {
        var nodes = list.ToList();
        var separators = Enumerable.Range(0, list.SeparatorCount).Select(list.GetSeparator).ToList();
        var comma = separators.Count > 0
            ? separators[System.Math.Max(0, System.Math.Min(index, separators.Count) - 1)]
            : SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space);
        var neighbour = index < nodes.Count ? nodes[index] : nodes[nodes.Count - 1];
        if (index < nodes.Count)
        {
            // Before the one it displaces: it takes that one's place, and that one follows after a separator like it.
            nodes.Insert(index, node.WithLeadingTrivia(neighbour.GetLeadingTrivia()));
            separators.Insert(index, comma);
        }
        else
        {
            nodes.Add(node.WithLeadingTrivia(neighbour.GetLeadingTrivia()));
            separators.Add(comma);
        }

        return SyntaxFactory.SeparatedList(nodes, separators);
    }

    private sealed class Plan(
        DocumentId declared, RecordDeclarationSyntax record, int index, bool binds,
        List<(DocumentId Document, ObjectCreationExpressionSyntax Creation, string Source)> creations)
    {
        public DocumentId Declared { get; } = declared;

        public RecordDeclarationSyntax Record { get; } = record;

        public int Index { get; } = index;

        public bool Binds { get; } = binds;

        public List<(DocumentId Document, ObjectCreationExpressionSyntax Creation, string Source)> Creations { get; } = creations;
    }
}
