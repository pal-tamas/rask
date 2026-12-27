using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK173 — a static method that hands back an unsaved aggregate — and, through <see cref="RetiredMarkerCodeFixProvider" />,
///     RASK351's private factory, which is no entry any more: the fix makes it the public opener under the same name and
///     parameters, so its call sites do not change.
/// </summary>
/// <remarks>
///     <code>
///     private static Supply Create(string note) =&gt; new() { Note = note };
///       → public static Task&lt;Supply&gt; Create(string note) =&gt; Create&lt;Supply&gt;(() =&gt; new Supply() { Note = note });
///     private static async Task&lt;DeliveryNote&gt; Create(DeliveryNoteDraft draft, int user) { …; return note; }
///       → public static Task&lt;DeliveryNote&gt; Create(DeliveryNoteDraft draft, int user) =&gt; Create&lt;DeliveryNote&gt;(async () =&gt;
///         { …; return note; });
///     </code>
///     A target-typed <c>new()</c> the factory returns is given its type, so the build lambda binds one overload alone.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PrivateFactoryCodeFixProvider))]
[Shared]
public sealed class PrivateFactoryCodeFixProvider : RaskCodeFixProvider<MethodDeclarationSyntax>
{
    private static readonly SyntaxKind[] Dropped =
    [
        SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ProtectedKeyword, SyntaxKind.PrivateKeyword,
        SyntaxKind.AsyncKeyword, SyntaxKind.StaticKeyword,
    ];

    // What every opener's modifiers start with; the factory's others (`new`, `unsafe`) follow.
    private static readonly string[] Opening = ["public", "static"];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK173"];

    protected override string Title => "Make it the public opener";

    protected override string EquivalenceKey => "RASK173_Opener";

    protected override Task<Document> FixAsync(Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken) =>
        OpenerAsync(document, node, cancellationToken);

    /// <summary>The factory <paramref name="node" /> made the public opener of the same name and parameters.</summary>
    internal static async Task<Document> OpenerAsync(Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken)
    {
        if (node.Parent is not ClassDeclarationSyntax type || node.Modifiers.Count == 0)
        {
            return document;
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var self = type.Identifier.ValueText;
        var awaits = node.Modifiers.Any(SyntaxKind.AsyncKeyword);
        var valueTask = node.ReturnType is GenericNameSyntax { Identifier.ValueText: "ValueTask" };
        var lambda = awaits ? "async () =>" : "() =>";

        string body;
        if (node.ExpressionBody is { } arrow)
        {
            var expression = Typed(arrow.Expression, self);
            body = valueTask && !awaits
                ? " => Create<" + self + ">(async () => await " + expression + ");"
                : " => Create<" + self + ">(" + lambda + " " + expression + ");";
        }
        else if (node.Body is { } block)
        {
            var indent = IndentOf(node, text);
            var written = Typed(block, self);
            body = valueTask && !awaits
                ? " => Create<" + self + ">(async () => await new global::System.Func<global::System.Threading.Tasks.ValueTask<" + self + ">>(() =>" +
                  NewlineOf(node) + indent + written + ")());"
                : " => Create<" + self + ">(" + lambda + NewlineOf(node) + indent + written + ");";
        }
        else
        {
            return document;
        }

        var kept = node.Modifiers.Where(static m => !Dropped.Any(k => m.IsKind(k))).Select(static m => m.Text);
        var header = string.Join(" ", Opening.Concat(kept)) + " Task<" + self + ">";
        var headerSpan = TextSpan.FromBounds(node.Modifiers[0].SpanStart, node.ReturnType.Span.End);
        var tail = (SyntaxNode?)node.ConstraintClauses.LastOrDefault() ?? node.ParameterList;
        var bodySpan = TextSpan.FromBounds(tail.Span.End, node.Span.End);
        var changes = new List<TextChange> { new(headerSpan, header), new(bodySpan, body) };
        if (await UsingDirectives.TasksAsync(document, node.SpanStart, cancellationToken).ConfigureAwait(false) is { } tasks)
        {
            changes.Insert(0, tasks);
        }

        return document.WithText(text.WithChanges(changes));
    }

    // The node's text with each target-typed `new()` it returns given the aggregate's type: `new() { … }` → `new Supply() { … }`.
    private static string Typed(SyntaxNode node, string self)
    {
        var returned = node.DescendantNodesAndSelf(static n => n is not (LambdaExpressionSyntax or LocalFunctionStatementSyntax or AnonymousMethodExpressionSyntax))
            .OfType<ImplicitObjectCreationExpressionSyntax>()
            .Where(n => ReferenceEquals(n, node) || n.Parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax)
            .Select(n => n.NewKeyword.Span.End - node.SpanStart)
            .OrderByDescending(static at => at)
            .ToList();
        var written = new StringBuilder(node.ToString());
        foreach (var at in returned)
        {
            written.Insert(at, " " + self);
        }

        return written.ToString();
    }

    // The whitespace the method's own line starts with.
    private static string IndentOf(MethodDeclarationSyntax node, SourceText text)
    {
        var line = text.Lines.GetLineFromPosition(node.SpanStart);
        var content = text.ToString(line.Span);
        return content.Substring(0, content.Length - content.TrimStart().Length);
    }

    private static string NewlineOf(SyntaxNode node)
    {
        var newline = node.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static t => t.IsKind(SyntaxKind.EndOfLineTrivia)).ToString();
        return newline.Length == 0 ? "\n" : newline;
    }
}
