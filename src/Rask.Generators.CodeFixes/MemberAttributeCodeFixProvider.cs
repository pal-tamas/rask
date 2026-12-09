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
///     RASK303 — writes the attribute a <c>Configure</c> line stands for on the member or class it is about, and deletes the
///     line: <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique(NameTaken);</c> becomes <c>[Unique(NameTaken)]</c> on
///     <c>Name</c>, <c>b.WhenReferenced("…");</c> <c>[InUse("…")]</c> on the class.
/// </summary>
/// <remarks>
///     The attribute goes on a line of its own, after the declaration's doc comment and its other attributes. Fix all does a
///     document, a project or a solution in one pass, so two lines about one member give it both attributes.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MemberAttributeCodeFixProvider))]
[Shared]
public sealed class MemberAttributeCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK303";
    private const string AttributeProperty = "Attribute";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await MoveAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Properties.TryGetValue(AttributeProperty, out var attribute) && attribute is not null && diagnostic.AdditionalLocations.Count == 1)
            {
                context.RegisterCodeFix(
                    CodeAction.Create($"Write [{attribute}] and delete the line", ct => MoveAsync(context.Document, [diagnostic], ct), Id),
                    diagnostic);
            }
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> MoveAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        // Each line's statement, and the attributes each declaration is to get, in the order the lines were written.
        var statements = new List<ExpressionStatementSyntax>();
        var attributes = new Dictionary<MemberDeclarationSyntax, List<string>>();
        foreach (var diagnostic in diagnostics.OrderBy(static d => d.Location.SourceSpan.Start))
        {
            if (!diagnostic.Properties.TryGetValue(AttributeProperty, out var attribute) || attribute is null ||
                diagnostic.AdditionalLocations.Count != 1 ||
                root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<ExpressionStatementSyntax>() is not { } statement ||
                root.FindNode(diagnostic.AdditionalLocations[0].SourceSpan) is not MemberDeclarationSyntax declaration)
            {
                continue;
            }

            statements.Add(statement);
            if (!attributes.TryGetValue(declaration, out var said))
            {
                attributes[declaration] = said = [];
            }

            said.Add(attribute);
        }

        if (statements.Count == 0)
        {
            return document;
        }

        // The file's own line break.
        var first = root.DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia));
        var newLine = first.IsKind(SyntaxKind.EndOfLineTrivia) ? first : CarriageReturnLineFeed;

        var tracked = root.TrackNodes(statements.Cast<SyntaxNode>().Concat(attributes.Keys));
        tracked = tracked.RemoveNodes(statements.Select(s => tracked.GetCurrentNode(s)!), SyntaxRemoveOptions.KeepNoTrivia | SyntaxRemoveOptions.KeepDirectives)!;
        foreach (var pair in attributes)
        {
            var current = tracked.GetCurrentNode(pair.Key)!;
            tracked = tracked.ReplaceNode(current, WithAttributes(current, pair.Value.Distinct(System.StringComparer.Ordinal), newLine));
        }

        return document.WithSyntaxRoot(tracked);
    }

    // The declaration with each attribute on a line of its own, after its doc comment and the attributes it has.
    private static MemberDeclarationSyntax WithAttributes(MemberDeclarationSyntax declaration, IEnumerable<string> attributes, SyntaxTrivia newLine)
    {
        var leading = declaration.GetLeadingTrivia();
        var indent = leading.LastOrDefault(static t => t.IsKind(SyntaxKind.WhitespaceTrivia));
        var indentation = indent == default ? TriviaList() : TriviaList(indent);
        var lists = attributes.Select(text => AttributeList(SingletonSeparatedList(Parsed(text)))
            .WithLeadingTrivia(indentation)
            .WithTrailingTrivia(newLine)).ToList();

        if (declaration.AttributeLists.Count > 0)
        {
            return declaration.AddAttributeLists([.. lists]);
        }

        // No attribute yet: the declaration's doc comment and indentation go before the first one, and its first keyword
        // keeps the indentation alone.
        lists[0] = lists[0].WithLeadingTrivia(leading);
        return declaration.WithLeadingTrivia(indentation).WithAttributeLists(List(lists));
    }

    // `Unique(CompanyTexts.NameTaken)` as an attribute: its name and its one argument, as the line wrote it.
    private static AttributeSyntax Parsed(string text)
    {
        var open = text.IndexOf('(');
        var name = IdentifierName(open < 0 ? text : text.Substring(0, open));
        if (open < 0)
        {
            return Attribute(name);
        }

        var argument = ParseExpression(text.Substring(open + 1, text.Length - open - 2));
        return Attribute(name, AttributeArgumentList(SingletonSeparatedList(AttributeArgument(argument))));
    }
}
