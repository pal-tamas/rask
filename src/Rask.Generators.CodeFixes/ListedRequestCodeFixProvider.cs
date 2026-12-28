using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK381 — an entry called with its request's members as parameters is handed the request:
///     <c>Product.Create(ProductName.Create("Tea"), price)</c> → <c>Product.Create(new() { Name = "Tea", Price = price.Value })</c>,
///     <c>Product.Update(id, version, name, note: "x")</c> → <c>Product.Update(id, version, new() { Name = name.Value, Note = "x" })</c>.
///     A parameter left out stays left out.
/// </summary>
/// <remarks>
///     Not offered where an argument says nothing the request can be told: rows held in a variable. A call among the arguments
///     of another is rewritten first, since the outer one's values are typed by it.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ListedRequestCodeFixProvider))]
[Shared]
public sealed class ListedRequestCodeFixProvider : CodeFixProvider
{
    private const string Title = "Hand it the request";
    private const string Key = "RASK381_Request";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK381"];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, _) => await FixAll(document, within: null, context.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        var node = root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        // A row is told at its `new`, a call at what it calls.
        var call = node is BaseObjectCreationExpressionSyntax ? node : (SyntaxNode?)node?.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (model is not null && call is not null && Rewritten(call, model, context.CancellationToken) is not null)
        {
            context.RegisterCodeFix(CodeAction.Create(Title, ct => FixAll(context.Document, call, ct), Key), diagnostic);
        }
    }

    // Every such call of the document — or of `within`, itself among them — innermost first.
    private static async Task<Document> FixAll(Document document, SyntaxNode? within, CancellationToken cancellationToken)
    {
        var scope = new SyntaxAnnotation();
        if (within is not null && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } whole)
        {
            document = document.WithSyntaxRoot(whole.ReplaceNode(within, within.WithAdditionalAnnotations(scope)));
        }

        while (true)
        {
            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            var part = within is null ? root : root?.GetAnnotatedNodes(scope).FirstOrDefault();
            if (root is null || model is null || part is null)
            {
                return document;
            }

            var written = new Dictionary<SyntaxNode, ExpressionSyntax>();
            foreach (var call in part.DescendantNodesAndSelf().Where(static n => n is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax))
            {
                if (Rewritten(call, model, cancellationToken) is { } rewritten)
                {
                    written[call] = rewritten;
                }
            }

            var innermost = written.Keys.Where(call => !call.DescendantNodes().Any(written.ContainsKey)).ToList();
            if (innermost.Count == 0)
            {
                return document;
            }

            document = document.WithSyntaxRoot(root.ReplaceNodes(innermost, (call, _) => written[call].WithTriviaFrom(call)));
        }
    }

    private static ExpressionSyntax? Rewritten(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) => node switch
    {
        InvocationExpressionSyntax call => Rewritten(call, model, cancellationToken),
        BaseObjectCreationExpressionSyntax made => RowRewritten(made, model, cancellationToken),
        _ => null,
    };

    // The call handed its request, or null for any other call and for one with an argument the request cannot be told.
    private static ExpressionSyntax? Rewritten(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (RequestCall.Of(call, model, cancellationToken) is not { } listed ||
            new RequestValue(listed.Request, model, cancellationToken).Assignments(listed.Given) is not { } assignments)
        {
            return null;
        }

        // Two openers of one parameter both take a `new()`, so there the request is named.
        var written = Written(call, listed, assignments, "new()");
        var named = Written(call, listed, assignments, "new " + listed.Request.ToMinimalDisplayString(model, call.SpanStart));
        return !Binds(call, written, model) && Binds(call, named, model) ? named : written;
    }

    // `new StampRow("paid", note)` → `new StampRow { Text = "paid", Note = note }`, each value as it was given: the row holds the same.
    private static ExpressionSyntax? RowRewritten(BaseObjectCreationExpressionSyntax made, SemanticModel model, CancellationToken cancellationToken)
    {
        if (RequestCall.RowOf(made, model, cancellationToken) is not var (_, given))
        {
            return null;
        }

        var created = made is ObjectCreationExpressionSyntax { Type: var type } ? "new " + type : "new()";
        return SyntaxFactory.ParseExpression(RequestValue.Creation(created, given.Select(static g => g.Member.Name + " = " + g.Argument.Expression)));
    }

    private static bool Binds(InvocationExpressionSyntax call, ExpressionSyntax written, SemanticModel model) =>
        model.GetSpeculativeSymbolInfo(call.SpanStart, written, SpeculativeBindingOption.BindAsExpression).Symbol is not null;

    private static ExpressionSyntax Written(InvocationExpressionSyntax call, RequestCall listed, List<string> assignments, string created)
    {
        var access = (MemberAccessExpressionSyntax)call.Expression;
        var text = new StringBuilder(access.Expression.WithoutLeadingTrivia().ToFullString()).Append(access.OperatorToken.ToFullString()).Append(listed.Entry).Append('(');
        foreach (var lead in listed.Lead)
        {
            text.Append(lead).Append(", ");
        }

        var comments = Comments.Of(call.ArgumentList, listed);
        text.Append(comments.Lines ? InLines(call, assignments, comments, created) : InOne(assignments, comments, created));
        if (listed.Token is { } token)
        {
            text.Append(", ").Append(token);
        }

        return SyntaxFactory.ParseExpression(text.Append(')').ToString());
    }

    // `new() { Name = "Tea", /* net */ Price = price.Value }`
    private static string InOne(List<string> assignments, Comments comments, string created)
    {
        var set = assignments.Select((a, i) => a.Length == 0
            ? ""
            : string.Concat(comments.Before[i].Select(static c => c + " ")) + a + string.Concat(comments.After[i].Select(static c => " " + c)));
        return RequestValue.Creation(created, set);
    }

    // The initializer a member a line, as the arguments were written, each beside the comments it had.
    private static string InLines(InvocationExpressionSyntax call, List<string> assignments, Comments comments, string created)
    {
        var source = call.SyntaxTree.GetText();
        var line = source.Lines.GetLineFromPosition(call.SpanStart).ToString();
        var indent = line.Substring(0, line.Length - line.TrimStart().Length);
        var end = source.ToString().IndexOf("\r\n", StringComparison.Ordinal) >= 0 ? "\r\n" : "\n";
        var last = assignments.FindLastIndex(static a => a.Length > 0);
        var text = new StringBuilder(created).Append(end).Append(indent).Append('{').Append(end);
        foreach (var comment in comments.Else)
        {
            text.Append(indent).Append("    ").Append(comment).Append(end);
        }

        for (var i = 0; i < assignments.Count; i++)
        {
            foreach (var comment in comments.Before[i])
            {
                text.Append(indent).Append("    ").Append(comment).Append(end);
            }

            if (assignments[i].Length > 0)
            {
                text.Append(indent).Append("    ").Append(assignments[i]).Append(i < last ? "," : "")
                    .Append(string.Concat(comments.After[i].Select(static c => " " + c))).Append(end);
            }
        }

        return text.Append(indent).Append('}').ToString();
    }

    /// <summary>The comments among a call's arguments, by the argument each stands before or after.</summary>
    /// <param name="before">Those before each argument of the request.</param>
    /// <param name="after">Those after each, past its comma too.</param>
    /// <param name="others">Those of the arguments the request does not take: the id, the version, the token.</param>
    /// <param name="lines">Whether the arguments stand on lines of their own, or a comment runs to the end of one.</param>
    private sealed class Comments(List<List<string>> before, List<List<string>> after, List<string> others, bool lines)
    {
        public List<List<string>> Before { get; } = before;

        public List<List<string>> After { get; } = after;

        public List<string> Else { get; } = others;

        public bool Lines { get; } = lines;

        public static Comments Of(ArgumentListSyntax list, RequestCall listed)
        {
            var before = new List<List<string>>();
            var after = new List<List<string>>();
            var others = new List<string>();
            var all = list.Arguments.GetWithSeparators();
            var lines = list.CloseParenToken.LeadingTrivia.Any(IsLineEnd);
            var set = listed.Given.Select(static g => g.Argument).ToList();
            var places = set.ToDictionary(static a => a, static _ => (Before: new List<string>(), After: new List<string>()));
            var opening = list.OpenParenToken.TrailingTrivia;
            for (var i = 0; i < all.Count; i += 2)
            {
                var argument = (ArgumentSyntax)all[i].AsNode()!;
                var ahead = opening.Concat(argument.GetLeadingTrivia()).ToList();
                var separator = i + 1 < all.Count ? all[i + 1].AsToken() : list.CloseParenToken;
                var behind = argument.GetTrailingTrivia().Concat(separator.LeadingTrivia).ToList();

                // Past the comma, what runs to the line's end is still this argument's; before another on that line it is the next one's.
                opening = i + 1 < all.Count ? separator.TrailingTrivia : default;
                if (opening.Any(IsLineEnd))
                {
                    behind.AddRange(opening);
                    opening = default;
                }

                lines |= ahead.Exists(IsLineEnd) || behind.Exists(IsLineEnd);
                if (places.TryGetValue(argument, out var place))
                {
                    place.Before.AddRange(Said(ahead));
                    place.After.AddRange(Said(behind));
                }
                else
                {
                    others.AddRange(Said(ahead.Concat(behind)));
                }
            }

            foreach (var argument in set)
            {
                before.Add(places[argument].Before);
                after.Add(places[argument].After);
            }

            return new Comments(before, after, others, lines || others.Count > 0);
        }

        private static bool IsLineEnd(SyntaxTrivia trivia) => trivia.IsKind(SyntaxKind.EndOfLineTrivia);

        private static IEnumerable<string> Said(IEnumerable<SyntaxTrivia> trivia) =>
            trivia.Where(static t => t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)).Select(static t => t.ToString());
    }
}
