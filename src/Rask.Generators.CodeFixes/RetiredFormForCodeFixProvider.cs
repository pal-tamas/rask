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
using Microsoft.CodeAnalysis.Formatting;
using Rask.Generators.Shared;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK337 — a <c>Form.For</c> becomes a form over its entry's request:
///     <c>Form.For(Driver.Create).Saved("…")[f =&gt; […]]</c> →
///     <c>Ui.Form.Model(Model).OnSubmit(async f =&gt; { await Driver.Create(f); Toast.Success("…"); })[f =&gt; […]]</c> over
///     <c>private readonly Driver.CreateRequest Model = new();</c>, and <c>Form.For(Driver.Update, Id)</c> over
///     <c>private Query&lt;Driver.UpdateRequest&gt; Model =&gt; Query(() =&gt; Driver.UpdateRequest.Of(Id));</c>.
/// </summary>
/// <remarks>
///     Not offered where the rewrite would lose or guess something: an aggregate that is not <c>partial</c> has no request, an id
///     that is a local is not one a member can ask by, and <c>.Starting(…)</c> and <c>.Missing(…)</c> have no step of their own —
///     the page sets the one on the request and lets the kit say the other. An editor (<c>Driver.Editor(…)</c>) is two pages.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredFormForCodeFixProvider))]
[Shared]
public sealed class RetiredFormForCodeFixProvider : CodeFixProvider
{
    private const string Title = "Write it over the entry's request";
    private const string Key = "RASK337_Request";
    private const string ModelName = "Model";

    // The steps the form over a request takes as they are.
    private static readonly HashSet<string> Kept = new(StringComparer.Ordinal)
    {
        "Id", "Class", "Style", "Data", "Attributes", "ConfirmLeave", "OnInvalidSubmit",
    };

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK337"];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, _) => await FixAll(document, context.CancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root is not null && model is not null &&
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } call &&
            Rewritten(root, call, model, context.CancellationToken) is { } rewritten)
        {
            context.RegisterCodeFix(CodeAction.Create(Title, ct => Written(context.Document, rewritten, ct), Key), diagnostic);
        }
    }

    // One at a time, each on a model that has seen the last: a member it adds may be the name the next one would take.
    private static async Task<Document> FixAll(Document document, CancellationToken cancellationToken)
    {
        while (true)
        {
            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            var next = root is null || model is null
                ? null
                : root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Select(call => Rewritten(root, call, model, cancellationToken))
                    .FirstOrDefault(static rewritten => rewritten is not null);
            if (next is null)
            {
                return document;
            }

            document = await Written(document, next, cancellationToken).ConfigureAwait(false);
        }
    }

    private static Task<Document> Written(Document document, SyntaxNode root, CancellationToken cancellationToken) =>
        Formatter.FormatAsync(document.WithSyntaxRoot(root), Formatter.Annotation, cancellationToken: cancellationToken);

    // The whole document with this one form rewritten and its model added to the component, or null where it is not mechanical.
    private static SyntaxNode? Rewritten(SyntaxNode root, InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (RetiredForm.Of(call, model, cancellationToken) is not { Aggregate: { } aggregate, Request: { } request } form ||
            call.FirstAncestorOrSelf<ClassDeclarationSyntax>() is not { } component ||
            model.Compilation.GetTypeByMetadataName("Rask.UiFormStart") is null ||
            (form.Id is not null && !IsAskedByAMember(form.Id, component, model, cancellationToken)) ||
            Chain.Of(call) is not { } chain ||
            FreeName(component, model, ((MemberAccessExpressionSyntax)form.Step).Name.Identifier.ValueText, cancellationToken) is not { } name)
        {
            return null;
        }

        var submitted = form.Step + "(" + (form.Id is null ? "" : form.Id + ", ") + chain.Parameter + ")";
        var submit = chain.After.Count == 0
            ? chain.Parameter + " => " + submitted
            : "async " + chain.Parameter + " => { await " + submitted + "; " + string.Join(" ", chain.After) + " }";
        var written = SyntaxFactory.ParseExpression("Ui.Form.Model(" + name + ").OnSubmit(" + submit + ")" + string.Concat(chain.Steps) + chain.Body)
            .WithTriviaFrom(chain.Whole);

        var named = aggregate.ToMinimalDisplayString(model, component.SpanStart) + "." + request.Name;
        var member = SyntaxFactory.ParseMemberDeclaration(form.Id is null
                ? "private readonly " + named + " " + name + " = new();"
                : "private Query<" + named + "> " + name + " => Query(() => " + named + ".Of(" + form.Id + "));")!
            .WithLeadingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)
            .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)
            .WithAdditionalAnnotations(Formatter.Annotation);
        var rewritten = component.ReplaceNode(chain.Whole, written);
        var before = rewritten.Members.IndexOf(static m => m.Modifiers.Any(SyntaxKind.OverrideKeyword));
        return root.ReplaceNode(component, rewritten.WithMembers(rewritten.Members.Insert(before < 0 ? rewritten.Members.Count : before, member)));
    }

    // Whether everything the id is read off belongs to the component, so a member of it can ask by it.
    private static bool IsAskedByAMember(ExpressionSyntax id, ClassDeclarationSyntax component, SemanticModel model, CancellationToken cancellationToken) =>
        id.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().All(name =>
            model.GetSymbolInfo(name, cancellationToken).Symbol is IFieldSymbol or IPropertySymbol or INamedTypeSymbol or INamespaceSymbol)
        && !id.DescendantNodesAndSelf().Any(static n => n is AwaitExpressionSyntax or AssignmentExpressionSyntax)
        && component.Span.Contains(id.Span);

    // `Model`, else `UpdateModel`; null when the component has both.
    private static string? FreeName(ClassDeclarationSyntax component, SemanticModel model, string step, CancellationToken cancellationToken)
    {
        var type = model.GetDeclaredSymbol(component, cancellationToken);
        return new[] { ModelName, step + ModelName }.FirstOrDefault(name => type is not null && type.GetMembers(name).IsEmpty);
    }

    /// <summary>The chain a <c>Form.For</c> opens: its steps, and its body.</summary>
    private sealed class Chain
    {
        private Chain(ExpressionSyntax whole, string parameter, string body, List<string> steps, List<string> after) =>
            (Whole, Parameter, Body, Steps, After) = (whole, parameter, body, steps, after);

        /// <summary>The whole expression, from <c>Form</c> to the closing bracket of its body.</summary>
        public ExpressionSyntax Whole { get; }

        /// <summary>What the body calls the form's model.</summary>
        public string Parameter { get; }

        /// <summary>The body with its brackets, as it is written.</summary>
        public string Body { get; }

        /// <summary>The steps kept, as they are written.</summary>
        public List<string> Steps { get; }

        /// <summary>What followed a save, as statements.</summary>
        public List<string> After { get; }

        /// <summary>The chain of <paramref name="call" />, or null for one with a step the form over a request has no word for.</summary>
        public static Chain? Of(InvocationExpressionSyntax call)
        {
            ExpressionSyntax at = call;
            var steps = new List<string>();
            var after = new List<string>();
            while (at.Parent is MemberAccessExpressionSyntax access && access.Expression == at && access.Parent is InvocationExpressionSyntax step)
            {
                var name = access.Name.Identifier.ValueText;
                var given = step.ArgumentList.Arguments;
                if (Kept.Contains(name))
                {
                    // The kit's form asks before it is left with nothing said.
                    if (!string.Equals(name, "ConfirmLeave", StringComparison.Ordinal) || given.Count > 0)
                    {
                        steps.Add("." + name + step.ArgumentList);
                    }
                }
                else if (string.Equals(name, "Saved", StringComparison.Ordinal) && given.Count == 1)
                {
                    after.Add("Toast.Success(" + given[0].Expression + ");");
                }
                else if (string.Equals(name, "OnSaved", StringComparison.Ordinal) && given.Count == 1 && Ran(given[0].Expression) is { } ran)
                {
                    after.Insert(0, ran);
                }
                else
                {
                    return null;
                }

                at = step;
            }

            return at.Parent is ElementAccessExpressionSyntax { ArgumentList: { Arguments: { Count: 1 } arguments } list } whole && whole.Expression == at &&
                   ParameterOf(arguments[0].Expression) is { } parameter
                ? new Chain(whole, parameter, list.ToString(), steps, after)
                : null;
        }

        // `.OnSaved(Close)` → `await Close();`, `.OnSaved(async () => await Close())` → `await Close();`.
        private static string? Ran(ExpressionSyntax handler) => handler switch
        {
            IdentifierNameSyntax or MemberAccessExpressionSyntax => "await " + handler + "();",
            ParenthesizedLambdaExpressionSyntax { ExpressionBody: AwaitExpressionSyntax awaited } => awaited + ";",
            ParenthesizedLambdaExpressionSyntax { AsyncKeyword.RawKind: 0, ExpressionBody: { } body } => "await " + body + ";",
            _ => null,
        };

        private static string? ParameterOf(ExpressionSyntax body) => body switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: { Count: 1 } parameters } => parameters[0].Identifier.ValueText,
            _ => null,
        };
    }
}
