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
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK138 — a form's write named otherwise than CRUD: <c>Register</c> (or <c>For</c>, <c>New</c>) becomes
///     <c>Create</c>, a main edit <c>Change</c> becomes <c>Update</c> (and the aggregate says <c>IUpdatable</c>).
/// </summary>
/// <remarks>
///     The aggregate's own method is renamed, and with it every call of its generated entries — <c>Supply.Register(…)</c>,
///     <c>Form.For(Supply.Register)</c>, <c>DryRunRegister</c>, <c>MayRegister</c> — and the form's input
///     (<c>SupplyRegisterInput</c>), which the generator writes again under the new name. Fix all renames every
///     aggregate the diagnostics name in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CrudRenameCodeFixProvider))]
[Shared]
public sealed class CrudRenameCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK138";

    // The analyzer's property names, restated: this assembly does not reference it.
    private const string OldNameProperty = "OldName";
    private const string NewNameProperty = "NewName";
    private const string UpdateName = "Update";

    // An entry, its dry run and its May: `Register`, `DryRunRegister`, `MayRegister`.
    private static readonly string[] EntryPrefixes = ["", "DryRun", "May"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => new RenameAll();

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (!diagnostic.Properties.TryGetValue(NewNameProperty, out var to) || to is null)
            {
                continue;
            }

            var solution = context.Document.Project.Solution;
            context.RegisterCodeFix(
                CodeAction.Create("Rename to '" + to + "'", ct => RenameAsync(solution, [diagnostic], ct), Id),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Solution> RenameAsync(Solution solution, IEnumerable<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var changes = new Dictionary<DocumentId, Dictionary<TextSpan, string>>();
        foreach (var diagnostic in diagnostics)
        {
            if (solution.GetDocument(diagnostic.Location.SourceTree) is { } document)
            {
                await CollectAsync(solution, document, diagnostic, changes, cancellationToken).ConfigureAwait(false);
            }
        }

        foreach (var pair in changes)
        {
            if (solution.GetDocument(pair.Key) is not { } changed)
            {
                continue;
            }

            var text = await changed.GetTextAsync(cancellationToken).ConfigureAwait(false);
            solution = solution.WithDocumentText(pair.Key, text.WithChanges(pair.Value.Select(static e => new TextChange(e.Key, e.Value))));
        }

        return solution;
    }

    private static async Task CollectAsync(
        Solution solution, Document document, Diagnostic diagnostic, Dictionary<DocumentId, Dictionary<TextSpan, string>> changes,
        CancellationToken cancellationToken)
    {
        if (!diagnostic.Properties.TryGetValue(OldNameProperty, out var from) || from is null ||
            !diagnostic.Properties.TryGetValue(NewNameProperty, out var to) || to is null ||
            await AggregateAtAsync(document, diagnostic.Location.SourceSpan, cancellationToken).ConfigureAwait(false) is not { } aggregate)
        {
            return;
        }

        foreach (var (symbol, oldName, newName) in Renamed(aggregate, from, to))
        {
            foreach (var location in symbol.Locations.Where(static l => l.IsInSource))
            {
                Add(solution, location, oldName, newName, changes);
            }

            foreach (var reference in await SymbolFinder.FindReferencesAsync(symbol, solution, cancellationToken).ConfigureAwait(false))
            {
                foreach (var found in reference.Locations)
                {
                    Add(solution, found.Location, oldName, newName, changes);
                }
            }
        }

        if (string.Equals(to, UpdateName, StringComparison.Ordinal) && !UpdatableMarker.Says(aggregate))
        {
            foreach (var tree in aggregate.DeclaringSyntaxReferences.Select(static r => r.SyntaxTree).Distinct())
            {
                if (solution.GetDocument(tree) is { } declaring &&
                    UpdatableMarker.DeclarationIn(aggregate, tree, cancellationToken) is { } declaration &&
                    await declaring.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model &&
                    UpdatableMarker.Adding(declaration, model) is { } change)
                {
                    Edits(changes, declaring.Id)[change.Span] = change.NewText!;
                    break;
                }
            }
        }
    }

    // The aggregate the diagnostic is about: the declaring type of the method it sits on, or the aggregate the entry a
    // form takes extends.
    private static async Task<INamedTypeSymbol?> AggregateAtAsync(Document document, TextSpan span, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return null;
        }

        var node = root.FindNode(span, getInnermostNodeForTie: true);
        if (node.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { } declaration && declaration.Identifier.Span.IntersectsWith(span))
        {
            return model.GetDeclaredSymbol(declaration, cancellationToken)?.ContainingType;
        }

        var info = model.GetSymbolInfo(node, cancellationToken);
        var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
        return symbol?.ContainingType switch
        {
            { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol extended } => extended,
            { } type => type,
            null => null,
        };
    }

    // What the rename touches, with the name each is written as before and after: the aggregate's own methods of the
    // name, its generated entries and their dry runs and May, and the form's input.
    private static IEnumerable<(ISymbol Symbol, string OldName, string NewName)> Renamed(INamedTypeSymbol aggregate, string from, string to)
    {
        foreach (var own in aggregate.GetMembers(from).OfType<IMethodSymbol>())
        {
            yield return (own, from, to);
        }

        var blocks = new[] { aggregate.Name + "Operations", aggregate.Name + "OperationForms" }
            .SelectMany(name => aggregate.ContainingNamespace.GetTypeMembers(name))
            .SelectMany(static holder => holder.GetMembers().OfType<INamedTypeSymbol>())
            .Where(static block => block.IsExtension)
            .ToList();
        foreach (var (prefix, block) in EntryPrefixes.SelectMany(prefix => blocks.Select(block => (prefix, block))))
        {
            foreach (var entry in block.GetMembers(prefix + from))
            {
                yield return (entry, prefix + from, prefix + to);
            }
        }

        foreach (var input in aggregate.ContainingNamespace.GetTypeMembers(aggregate.Name + from + "Input"))
        {
            yield return (input, aggregate.Name + from + "Input", aggregate.Name + to + "Input");
        }
    }

    // A written occurrence of the old name, in a document a person edits (generated ones are written again).
    private static void Add(
        Solution solution, Location location, string oldName, string newName, Dictionary<DocumentId, Dictionary<TextSpan, string>> changes)
    {
        if (location.SourceTree is not { } tree || solution.GetDocument(tree) is not { } document ||
            !string.Equals(tree.GetText().ToString(location.SourceSpan), oldName, StringComparison.Ordinal))
        {
            return;
        }

        Edits(changes, document.Id)[location.SourceSpan] = newName;
    }

    private static Dictionary<TextSpan, string> Edits(Dictionary<DocumentId, Dictionary<TextSpan, string>> changes, DocumentId id)
    {
        if (!changes.TryGetValue(id, out var edits))
        {
            edits = [];
            changes[id] = edits;
        }

        return edits;
    }

    // Every diagnostic in the scope renamed in one pass, so two that rename the same aggregate do not fight.
    private sealed class RenameAll : FixAllProvider
    {
        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() =>
            [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            var diagnostics = new List<Diagnostic>();
            switch (fixAllContext.Scope)
            {
                case FixAllScope.Document when fixAllContext.Document is { } document:
                    diagnostics.AddRange(await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false));
                    break;
                case FixAllScope.Project:
                    diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(fixAllContext.Project).ConfigureAwait(false));
                    break;
                default:
                    foreach (var project in fixAllContext.Solution.Projects)
                    {
                        diagnostics.AddRange(await fixAllContext.GetAllDiagnosticsAsync(project).ConfigureAwait(false));
                    }

                    break;
            }

            var solution = fixAllContext.Solution;
            return CodeAction.Create(
                "Rename to the CRUD names",
                ct => RenameAsync(solution, diagnostics.Where(static d => string.Equals(d.Id, Id, StringComparison.Ordinal)), ct),
                fixAllContext.CodeActionEquivalenceKey);
        }
    }
}
