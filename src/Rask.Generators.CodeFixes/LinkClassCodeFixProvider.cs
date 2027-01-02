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
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Rask.Generators.Shared;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     Quick-fix for RASK386: <c>HasMany&lt;MastLamp&gt; Lamps</c> becomes <c>BelongsToMany&lt;Lamp&gt; Lamps</c>, the class goes, and
///     what its <c>Configure</c> said of the table is said in the aggregate's, <c>b.Reference(m =&gt; m.Lamps)…</c>.
/// </summary>
/// <remarks>
///     Offered only where the table surely stays the one it is (<see cref="LinkClassTable" />): no migration follows. What used the class
///     elsewhere, a query or the row an entry made, is the compiler's to name. No Fix all: one class at a time.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(LinkClassCodeFixProvider))]
[Shared]
public sealed class LinkClassCodeFixProvider : CodeFixProvider
{
    private const string Builders = "Microsoft.EntityFrameworkCore.Metadata.Builders";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK386"];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(context.Diagnostics[0].Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>() is not { Parent: ClassDeclarationSyntax owner } node ||
            model?.GetDeclaredSymbol(node, context.CancellationToken) is not { Type: INamedTypeSymbol { Arity: 1 } list } property ||
            list.TypeArguments[0] is not INamedTypeSymbol link ||
            LinkClass.TargetOf(property.ContainingType, link) is not { } target ||
            WrittenOnce(link) is not { } written ||
            await written.GetSyntaxAsync(context.CancellationToken).ConfigureAwait(false) is not ClassDeclarationSyntax declared ||
            context.Document.Project.Solution.GetDocument(written.SyntaxTree) is not { } declaring ||
            LinkClassTable.Read(property, link, target, declared) is not { } mapping)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Keep the ids with no class",
                ct => ApplyAsync(context.Document, owner, node, target.Name, mapping, declaring, declared, ct),
                "RASK386_BelongsToMany"),
            context.Diagnostics[0]);
    }

    // The one place the class is written in, its generated half aside; null where it is written in several.
    private static SyntaxReference? WrittenOnce(INamedTypeSymbol link)
    {
        var written = link.DeclaringSyntaxReferences.Where(static r => !r.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.Ordinal)).ToList();
        return written.Count == 1 ? written[0] : null;
    }

    private static async Task<Solution> ApplyAsync(
        Document document, ClassDeclarationSyntax owner, PropertyDeclarationSyntax node, string target, string mapping,
        Document declaring, ClassDeclarationSyntax declared, CancellationToken cancellationToken)
    {
        var solution = new SolutionEditor(document.Project.Solution);
        var editor = await solution.GetDocumentEditorAsync(document.Id, cancellationToken).ConfigureAwait(false);
        var list = node.Type.ToString().Contains("HasOneOrMany") ? "BelongsToOneOrMany" : "BelongsToMany";
        editor.ReplaceNode(node.Type, SyntaxFactory.ParseTypeName($"{list}<{target}>").WithTriviaFrom(node.Type));
        if (mapping.Length > 0)
        {
            Configure(editor, owner, node.Identifier.ValueText, mapping);
        }

        var other = await solution.GetDocumentEditorAsync(declaring.Id, cancellationToken).ConfigureAwait(false);
        other.RemoveNode(declared, SyntaxRemoveOptions.KeepNoTrivia);

        var changed = solution.GetChangedSolution();
        if (mapping.Length > 0)
        {
            changed = await WithBuildersAsync(changed, document.Id, cancellationToken).ConfigureAwait(false);
        }

        // A file of its own that held the class alone goes with it.
        return declaring.Id != document.Id &&
               await changed.GetDocument(declaring.Id)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } rest &&
               !rest.DescendantNodes().OfType<MemberDeclarationSyntax>().Any(static m => m is not BaseNamespaceDeclarationSyntax)
            ? changed.RemoveDocument(declaring.Id)
            : changed;
    }

    // The line in the aggregate's own Configure, which is written where there is none.
    private static void Configure(DocumentEditor editor, ClassDeclarationSyntax owner, string property, string mapping)
    {
        var configure = owner.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(static m =>
            string.Equals(m.Identifier.ValueText, "Configure", StringComparison.Ordinal) && m.ParameterList.Parameters.Count == 1);
        var builder = configure?.ParameterList.Parameters[0].Identifier.ValueText ?? "b";
        var line = $"{builder}.Reference(x => x.{property}){mapping}";
        if (configure is null)
        {
            var last = owner.Members[owner.Members.Count - 1];
            var end = last.GetTrailingTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString() is { Length: > 0 } newline ? newline : "\n";
            var indent = string.Concat(last.GetLeadingTrivia().Reverse().TakeWhile(static t => t.IsKind(SyntaxKind.WhitespaceTrivia)));
            editor.InsertAfter(last, SyntaxFactory.ParseMemberDeclaration(
                $"{end}{indent}public static void Configure(EntityTypeBuilder<{owner.Identifier.ValueText}> b) =>{end}{indent}    {line};{end}")!);
            return;
        }

        var said = SyntaxFactory.ParseStatement(line + ";");
        if (configure.Body is { } body)
        {
            var before = body.Statements.LastOrDefault();
            said = before is null ? said : said.WithTriviaFrom(before);
            editor.ReplaceNode(body, body.AddStatements(said));
            return;
        }

        var first = SyntaxFactory.ExpressionStatement(configure.ExpressionBody!.Expression.WithoutTrivia());
        editor.ReplaceNode(configure, configure
            .WithExpressionBody(null)
            .WithSemicolonToken(default)
            .WithBody(SyntaxFactory.Block(first, said))
            .WithAdditionalAnnotations(Microsoft.CodeAnalysis.Formatting.Formatter.Annotation));
    }

    private static async Task<Solution> WithBuildersAsync(Solution solution, DocumentId id, CancellationToken cancellationToken) =>
        await solution.GetDocument(id)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is CompilationUnitSyntax unit
            ? solution.WithDocumentSyntaxRoot(id, UsingDirectives.With(unit, Builders))
            : solution;
}
