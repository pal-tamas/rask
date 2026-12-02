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

namespace Rask.Generators.CodeFixes;

/// <summary>
///     The gate's entry became a method: <c>Authorize.Role("admin")</c> is <c>Authorize("admin")</c>,
///     <c>Authorize.Roles("admin", "editor")</c> is <c>Authorize("admin,editor")</c>, and a bare <c>Authorize.Policy(…)</c>,
///     <c>Authorize.Authorized(…)</c> or <c>Authorize[…]</c> opens with <c>Authorize()</c>. The renamed slot moves with it:
///     <c>.Authorizing(…)</c> is <c>.Checking[…]</c>.
/// </summary>
/// <remarks>
///     There is no RASK id to hang this on: the old property cannot survive beside the methods that took its name, so what
///     the old spelling meets is the compiler — CS0119 inside a component (the name is the inherited method group),
///     CS0117 where the type is in scope instead, CS0021 for the bare indexer — and CS1061 for an <c>.Authorizing</c> step
///     on a gate already spelled the new way. Each is offered only where the name binds to Rask's own gate.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredAuthorizeEntryCodeFixProvider))]
[Shared]
public sealed class RetiredAuthorizeEntryCodeFixProvider : CodeFixProvider
{
    private const string Entry = "Authorize";
    private const string GateType = "Rask.Core.Components.Authorize";
    private const string OldSlot = "Authorizing";
    private const string NewSlot = "Checking";
    private const string Title = "Use Authorize(…)";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["CS0119", "CS0117", "CS0021", "CS1061"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        var diagnostic = context.Diagnostics[0];
        var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (string.Equals(diagnostic.Id, "CS1061", StringComparison.Ordinal))
        {
            if (OldSlotStep(node, model, context.CancellationToken) is { Parent: InvocationExpressionSyntax step } access && step.Expression == access)
            {
                context.RegisterCodeFix(
                    CodeAction.Create("Use .Checking[…]", ct => RenameAsync(context.Document, [step], ct), "RetiredAuthorizeEntry_Checking"),
                    diagnostic);
            }

            return;
        }

        if (OldEntry(node) is { } entry && BindsToTheGate(entry, model, context.CancellationToken))
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => RewriteChainAsync(context.Document, entry, ct), "RetiredAuthorizeEntry"),
                diagnostic);
        }
    }

    // The `Authorize` of `Authorize.X…` or `Authorize[…]`, at the diagnostic or around it.
    private static IdentifierNameSyntax? OldEntry(SyntaxNode node) =>
        node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().FirstOrDefault(IsOldEntry)
        ?? node.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>()
            .Select(static access => access.Expression).OfType<IdentifierNameSyntax>().FirstOrDefault(IsOldEntry);

    private static bool IsOldEntry(IdentifierNameSyntax id) =>
        string.Equals(id.Identifier.ValueText, Entry, StringComparison.Ordinal)
        && (id.Parent is MemberAccessExpressionSyntax access && access.Expression == id
            || id.Parent is ElementAccessExpressionSyntax element && element.Expression == id);

    // Rask's gate, whichever way the name binds now: the inherited/imported entry methods, or the component type.
    private static bool BindsToTheGate(IdentifierNameSyntax id, SemanticModel model, CancellationToken cancellationToken)
    {
        var info = model.GetSymbolInfo(id, cancellationToken);
        var symbols = info.Symbol is { } symbol ? ImmutableArray.Create(symbol) : info.CandidateSymbols;
        return symbols.Any(static s => s switch
        {
            INamedTypeSymbol type => string.Equals(type.ToDisplayString(), GateType, StringComparison.Ordinal),
            IMethodSymbol method => string.Equals(method.Name, Entry, StringComparison.Ordinal)
                                    && string.Equals(method.ReturnType.ToDisplayString(), GateType, StringComparison.Ordinal),
            _ => false,
        });
    }

    private static MemberAccessExpressionSyntax? OldSlotStep(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        var step = node.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>()
            .FirstOrDefault(static access => string.Equals(access.Name.Identifier.ValueText, OldSlot, StringComparison.Ordinal));
        return step is not null
               && string.Equals(model.GetTypeInfo(step.Expression, cancellationToken).Type?.ToDisplayString(), GateType, StringComparison.Ordinal)
            ? step
            : null;
    }

    private static async Task<Document> RewriteChainAsync(Document document, IdentifierNameSyntax entry, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        // `Authorize.Role(x)` / `Authorize.Roles(a, b)` become the call itself; anything else gets `()` after the name.
        SyntaxNode opening;
        SyntaxNode opened;
        if (entry.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Role" or "Roles" } access
            && access.Parent is InvocationExpressionSyntax call && call.Expression == access
            && call.ArgumentList.Arguments.Count > 0)
        {
            opening = call;
            opened = SyntaxFactory.InvocationExpression(
                    SyntaxFactory.IdentifierName(Entry),
                    SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(SyntaxFactory.Argument(Roles(call.ArgumentList)))))
                .WithTriviaFrom(call);
        }
        else
        {
            opening = entry;
            opened = SyntaxFactory.InvocationExpression(entry.WithoutTrivia(), SyntaxFactory.ArgumentList()).WithTriviaFrom(entry);
        }

        var renamed = OldSlotsAbove((ExpressionSyntax)opening);
        var rewritten = root.ReplaceNodes(
            renamed.Cast<SyntaxNode>().Append(opening),
            (original, rewrittenNode) => original == opening ? opened : Slotted((InvocationExpressionSyntax)rewrittenNode));
        return document.WithSyntaxRoot(rewritten);
    }

    private static async Task<Document> RenameAsync(Document document, IReadOnlyList<InvocationExpressionSyntax> steps, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        return root is null
            ? document
            : document.WithSyntaxRoot(root.ReplaceNodes(steps, static (_, rewritten) => Slotted(rewritten)));
    }

    // `.Authorizing(x)` → `.Checking[x]`: the outcome is a slot filled by its indexer now.
    private static ExpressionSyntax Slotted(InvocationExpressionSyntax step) =>
        step.Expression is MemberAccessExpressionSyntax access
            ? SyntaxFactory.ElementAccessExpression(
                    access.WithName(NewSlotName(access.Name)),
                    SyntaxFactory.BracketedArgumentList(step.ArgumentList.Arguments))
                .WithTriviaFrom(step)
            : step;

    // One role is the argument as written; several literals join into one; anything else is joined at run time.
    private static ExpressionSyntax Roles(ArgumentListSyntax arguments)
    {
        var values = arguments.Arguments.Select(static a => a.Expression).ToList();
        if (values.Count == 1)
        {
            return values[0].WithoutTrivia();
        }

        if (values.All(static v => v.IsKind(SyntaxKind.StringLiteralExpression)))
        {
            var joined = string.Join(",", values.Select(static v => ((LiteralExpressionSyntax)v).Token.ValueText));
            return SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(joined));
        }

        return SyntaxFactory.ParseExpression("string.Join(\",\", " + string.Join(", ", values.Select(static v => v.WithoutTrivia().ToString())) + ")");
    }

    // The `.Authorizing(…)` steps of the chain the entry opens, walked up from it.
    private static List<InvocationExpressionSyntax> OldSlotsAbove(ExpressionSyntax opening)
    {
        var steps = new List<InvocationExpressionSyntax>();
        for (var next = Outer(opening); next is not null; next = Outer(next))
        {
            if (next is MemberAccessExpressionSyntax access
                && string.Equals(access.Name.Identifier.ValueText, OldSlot, StringComparison.Ordinal)
                && access.Parent is InvocationExpressionSyntax step && step.Expression == access)
            {
                steps.Add(step);
            }
        }

        return steps;
    }

    // The next link of the chain: the step, call or indexer `current` is the receiver of.
    private static SyntaxNode? Outer(SyntaxNode current) => current.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == current => access,
        InvocationExpressionSyntax call when call.Expression == current => call,
        ElementAccessExpressionSyntax element when element.Expression == current => element,
        _ => null,
    };

    private static IdentifierNameSyntax NewSlotName(SimpleNameSyntax name) =>
        SyntaxFactory.IdentifierName(NewSlot).WithTriviaFrom(name);
}
