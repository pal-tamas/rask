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
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK169 — moves a column's size from <c>Configure</c> into the value object: <c>b.Property(x =&gt;
///     x.Driver).HasMaxLength(100)</c> over a <c>DriverName(string Value) : Text(Value)</c> becomes <c>Text(Value,
///     MaxLength: 100)</c> and the call comes out of its chain, the statement with it when nothing else is left.
/// </summary>
/// <remarks>
///     The analyzer offers it only where every column of the value object was given that size, so the column stays what
///     it was. A size written as a constant the value object can see is written as that constant. Fix all moves every
///     one of a document, a project or a solution in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(FacetIntoValueObjectCodeFixProvider))]
[Shared]
public sealed class FacetIntoValueObjectCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK169";
    private const string Title = "Declare the size in the value object";

    // Kept in step with ValueObjectFacetOwnerAnalyzer, which this assembly cannot reference.
    private const string ValueObjectKey = "ValueObject";
    private const string ConstantSuffix = ".Constant";
    private static readonly string[] Facets = ["MaxLength", "Precision", "Scale"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => new MoveAll();

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics.Where(static d => d.Properties.ContainsKey(ValueObjectKey)))
        {
            var document = context.Document;
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => MoveAsync(document.Project.Solution, [(document.Id, diagnostic)], ct), Id),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Solution> MoveAsync(
        Solution solution, IReadOnlyList<(DocumentId Document, Diagnostic Diagnostic)> found, CancellationToken cancellationToken)
    {
        var projects = found.Select(static f => f.Document.ProjectId).Distinct().ToList();

        foreach (var calls in found.GroupBy(static f => f.Document))
        {
            if (solution.GetDocument(calls.Key) is { } document)
            {
                var edited = await ConventionRestatedCodeFixProvider.DeleteAsync(
                    document, calls.Select(static c => c.Diagnostic.Location.SourceSpan), cancellationToken).ConfigureAwait(false);
                solution = edited.Project.Solution;
            }
        }

        foreach (var valueObject in found.GroupBy(static f => f.Diagnostic.Properties[ValueObjectKey]!, System.StringComparer.Ordinal))
        {
            solution = await DeclareAsync(solution, projects, valueObject.Key, Arguments(valueObject.First().Diagnostic), cancellationToken)
                .ConfigureAwait(false);
        }

        return solution;
    }

    // `MaxLength: 100`, `Precision: 18, Scale: 4` — each as a constant when the call wrote one the value object can see.
    private static List<ArgumentSyntax> Arguments(Diagnostic diagnostic)
    {
        var arguments = new List<ArgumentSyntax>();
        foreach (var facet in Facets)
        {
            if (!diagnostic.Properties.TryGetValue(facet, out var value) || value is null)
            {
                continue;
            }

            var written = diagnostic.Properties.TryGetValue(facet + ConstantSuffix, out var constant) && constant is not null ? constant : value;
            arguments.Add(Argument(NameColon(IdentifierName(facet)).WithTrailingTrivia(Space), default, ParseExpression(written)));
        }

        return arguments;
    }

    // Writes the arguments into the value object's base call, wherever in the solution it is declared.
    private static async Task<Solution> DeclareAsync(
        Solution solution, List<ProjectId> first, string metadataName, List<ArgumentSyntax> arguments, CancellationToken cancellationToken)
    {
        var projects = first.Select(solution.GetProject).Concat(solution.Projects).OfType<Project>().Distinct();
        foreach (var project in projects)
        {
            var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
            if (compilation?.GetTypeByMetadataName(metadataName) is not { } type)
            {
                continue;
            }

            foreach (var reference in type.DeclaringSyntaxReferences)
            {
                if (solution.GetDocument(reference.SyntaxTree) is not { } document ||
                    await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not RecordDeclarationSyntax record ||
                    record.BaseList?.Types.OfType<PrimaryConstructorBaseTypeSyntax>().FirstOrDefault() is not { } baseCall)
                {
                    continue;
                }

                var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
                return root is null
                    ? solution
                    : solution.WithDocumentSyntaxRoot(document.Id, root.ReplaceNode(baseCall.ArgumentList, With(baseCall.ArgumentList, arguments)));
            }
        }

        return solution;
    }

    // The base call's arguments with the new ones after its positional ones: `Text(Value, MaxLength: 100, Trim: false)`.
    private static ArgumentListSyntax With(ArgumentListSyntax list, List<ArgumentSyntax> added)
    {
        var items = list.Arguments.GetWithSeparators();
        var positional = list.Arguments.TakeWhile(static a => a.NameColon is null).Count();
        var comma = Token(SyntaxKind.CommaToken).WithTrailingTrivia(Space);
        foreach (var argument in added)
        {
            if (positional == list.Arguments.Count)
            {
                items = items.Count == 0 ? items.Add(argument) : items.Add(comma).Add(argument);
            }
            else
            {
                items = items.Insert(2 * positional, comma).Insert(2 * positional, argument);
            }

            positional++;
            list = list.WithArguments(SeparatedList<ArgumentSyntax>(items));
        }

        return list;
    }

    // Every RASK169 of the scope, moved in one pass: the calls out of each document, then each value object once.
    private sealed class MoveAll : FixAllProvider
    {
        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
        {
            var documents = fixAllContext.Scope switch
            {
                FixAllScope.Document when fixAllContext.Document is { } document => new List<Document> { document },
                FixAllScope.Project => fixAllContext.Project.Documents.ToList(),
                FixAllScope.Solution => fixAllContext.Solution.Projects.SelectMany(static p => p.Documents).ToList(),
                _ => new List<Document>(),
            };

            var found = new List<(DocumentId, Diagnostic)>();
            foreach (var document in documents)
            {
                var diagnostics = await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false);
                found.AddRange(diagnostics.Where(static d => d.Properties.ContainsKey(ValueObjectKey)).Select(d => (document.Id, d)));
            }

            return found.Count == 0
                ? null
                : CodeAction.Create(Title, ct => MoveAsync(fixAllContext.Solution, found, ct), Id);
        }
    }
}
