using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK134 (a class made a markup host the retired way): drop the `: RaskMarkup` base or the `[RaskMarkup]`
// attribute and import the project's Markup class below the namespace line instead. A name the import cannot reach (a
// component of the file's own namespace) is RASK118's next, with its own fix.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredMarkupHostCodeFixProvider))]
[Shared]
public sealed class RetiredMarkupHostCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK134");

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.TryGetValue(MarkupImport.ClassProperty, out var markup) || markup is null)
        {
            return;
        }

        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var node = root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (root is null || node?.FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } declaration)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                $"Use 'using static {markup};' instead",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(Fix(root, declaration, node, markup))),
                "RASK134_ImportMarkup"),
            diagnostic);
    }

    private static SyntaxNode Fix(SyntaxNode root, ClassDeclarationSyntax declaration, SyntaxNode node, string markup)
    {
        var bare = declaration;
        if (node.FirstAncestorOrSelf<AttributeSyntax>() is { } attribute)
        {
            bare = WithoutAttribute(declaration, attribute);
        }
        else if (node.FirstAncestorOrSelf<BaseTypeSyntax>() is { } baseType)
        {
            bare = WithoutBase(declaration, baseType);
        }

        var mark = new SyntaxAnnotation();
        var replaced = root.ReplaceNode(declaration, bare.WithAdditionalAnnotations(mark));
        return MarkupImport.WithImport(replaced, replaced.GetAnnotatedNodes(mark).First(), markup);
    }

    // The attribute goes; a list left empty goes with it, keeping the declaration's leading trivia (its doc comment).
    private static ClassDeclarationSyntax WithoutAttribute(ClassDeclarationSyntax declaration, AttributeSyntax attribute)
    {
        if (attribute.Parent is not AttributeListSyntax list)
        {
            return declaration;
        }

        if (list.Attributes.Count > 1)
        {
            return declaration.ReplaceNode(list, list.WithAttributes(list.Attributes.Remove(attribute)));
        }

        var leading = list.GetLeadingTrivia();
        var remaining = declaration.WithAttributeLists(declaration.AttributeLists.Remove(list));
        return remaining.WithLeadingTrivia(leading.AddRange(StripIndentation(remaining.GetLeadingTrivia(), leading)));
    }

    // The base goes; with nothing left the whole `: …` goes, and the space before it.
    private static ClassDeclarationSyntax WithoutBase(ClassDeclarationSyntax declaration, BaseTypeSyntax baseType)
    {
        if (declaration.BaseList is not { } bases)
        {
            return declaration;
        }

        if (bases.Types.Count > 1)
        {
            var kept = bases.Types.Remove(baseType);
            return declaration.WithBaseList(bases.WithTypes(kept));
        }

        var trailing = bases.GetTrailingTrivia();
        var withoutBases = declaration.WithBaseList(null);
        var beforeBases = withoutBases.TypeParameterList is { } typeParameters ? typeParameters.GetLastToken() : withoutBases.Identifier;
        return withoutBases.ReplaceToken(beforeBases, beforeBases.WithTrailingTrivia(trailing));
    }

    // The declaration's own leading trivia after a removed attribute line, minus the indentation that line already had.
    private static SyntaxTriviaList StripIndentation(SyntaxTriviaList own, SyntaxTriviaList removed) =>
        removed.Count > 0 && removed[removed.Count - 1].IsKind(SyntaxKind.WhitespaceTrivia)
                          && own.Count > 0 && own[0].IsKind(SyntaxKind.WhitespaceTrivia)
            ? SyntaxFactory.TriviaList(own.Skip(1))
            : own;
}
