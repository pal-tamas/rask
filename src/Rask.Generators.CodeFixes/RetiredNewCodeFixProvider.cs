using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK379 — the retired <c>X.New(…)</c> and the save that follows it at once become the entry:
///     <c>var x = X.New(r); await x.Save();</c> → <c>var x = await X.Create(r);</c>, <c>await X.New(r).Save();</c> →
///     <c>await X.Create(r);</c>, and <c>db.AddRange(rows.Select(r =&gt; X.New(r))); await db.SaveChangesAsync();</c> →
///     <c>await X.Create(rows);</c>.
/// </summary>
/// <remarks>
///     Offered only where nothing stands between the two and the entry binds: a step run before the save belongs in the
///     opener's <c>before:</c>, which the message says and nobody else can write. The many are offered only for a context the
///     method made for this alone, whose declaration goes too — any other may hold more that its save writes.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredNewCodeFixProvider))]
[Shared]
public sealed class RetiredNewCodeFixProvider : RaskCodeFixProvider<MemberAccessExpressionSyntax>
{
    private const string CreateName = "Create";
    private const string TokenName = "cancellationToken";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK379"];

    protected override string Title => "Create it through its entry";

    protected override string EquivalenceKey => "RASK379_Create";

    protected override async Task<bool> CanFixAsync(CodeFixContext context, MemberAccessExpressionSyntax node) =>
        await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is { } model &&
        PlanOf(node, model, context.CancellationToken) is not null;

    protected override async Task<Document> FixAsync(Document document, MemberAccessExpressionSyntax node, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null || PlanOf(node, model, cancellationToken) is not { } plan)
        {
            return document;
        }

        var tracked = root.TrackNodes(plan.Gone.Cast<SyntaxNode>().Append(plan.Old));
        tracked = tracked.ReplaceNode(tracked.GetCurrentNode(plan.Old)!, plan.With.WithTriviaFrom(plan.Old));
        foreach (var gone in plan.Gone)
        {
            tracked = tracked.RemoveNode(tracked.GetCurrentNode(gone)!, SyntaxRemoveOptions.KeepUnbalancedDirectives) ?? tracked;
        }

        return document.WithSyntaxRoot(tracked);
    }

    // One node written anew, and the statements it makes needless.
    private sealed class Plan(SyntaxNode old, SyntaxNode with, IReadOnlyList<StatementSyntax> gone)
    {
        public SyntaxNode Old { get; } = old;

        public SyntaxNode With { get; } = with;

        public IReadOnlyList<StatementSyntax> Gone { get; } = gone;
    }

    private static Plan? PlanOf(MemberAccessExpressionSyntax node, SemanticModel model, CancellationToken cancellationToken)
    {
        if (node.Parent is not InvocationExpressionSyntax made || made.Expression != node)
        {
            // `rows.Select(X.New)`: the many alone hand the method over.
            return Many(node, node, model, cancellationToken);
        }

        return SavedAtOnce(node, made, model) ?? SavedNext(node, made, model) ?? Many(node, made, model, cancellationToken);
    }

    // `await X.New(r).Save();`
    private static Plan? SavedAtOnce(MemberAccessExpressionSyntax node, InvocationExpressionSyntax made, SemanticModel model) =>
        made.Parent is MemberAccessExpressionSyntax access && access.Expression == made && access.Parent is InvocationExpressionSyntax save &&
        TokenOf(save) is var (token, saves) && saves && One(node, made, token, model) is { } entry
            ? new Plan(save, entry, [])
            : null;

    // `var x = X.New(r);` and, next, `await x.Save();`
    private static Plan? SavedNext(MemberAccessExpressionSyntax node, InvocationExpressionSyntax made, SemanticModel model)
    {
        if (made.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } ||
            variable.Parent?.Parent is not LocalDeclarationStatementSyntax { Declaration.Variables.Count: 1 } declaration ||
            Next(declaration) is not { } next || Awaited(next) is not { } save ||
            save.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax saved } ||
            !Same(saved.Identifier, variable.Identifier.ValueText) ||
            TokenOf(save) is not (var token, true) ||
            One(node, made, token, model) is not { } entry)
        {
            return null;
        }

        return new Plan(made, SyntaxFactory.AwaitExpression(entry.WithLeadingTrivia(SyntaxFactory.Space)), [next]);
    }

    // `db.AddRange(rows.Select(r => X.New(r)));` and, next, `await db.SaveChangesAsync();`, on a context made for it.
    private static Plan? Many(MemberAccessExpressionSyntax node, ExpressionSyntax made, SemanticModel model, CancellationToken cancellationToken)
    {
        if (Selected(made) is not var (select, rows) ||
            select.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } add } ||
            add is not { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddRange" } added, Parent: ExpressionStatementSyntax staged } ||
            Next(staged) is not { } next || Awaited(next) is not { } save ||
            save.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax context, Name.Identifier.ValueText: "SaveChangesAsync" } ||
            !Same(Leftmost(added), context.Identifier.ValueText) ||
            MadeForThis(staged, context.Identifier.ValueText) is not { } declaration ||
            !TakesMany(node, made, select, model, cancellationToken))
        {
            return null;
        }

        var arguments = new List<ArgumentSyntax> { SyntaxFactory.Argument(rows.WithoutTrivia()) };
        if (save.ArgumentList.Arguments.Count > 0)
        {
            arguments.Add(Token(save.ArgumentList.Arguments[0].Expression));
        }

        var entry = SyntaxFactory.AwaitExpression(Entry(node, arguments).WithLeadingTrivia(SyntaxFactory.Space));
        return new Plan(staged, SyntaxFactory.ExpressionStatement(entry), [declaration, next]);
    }

    // The `rows.Select(…)` the New is handed over in, and the rows the entry is handed: those selected from where each is
    // made of the row itself, else the rows selected into what it is made of.
    private static (InvocationExpressionSyntax Select, ExpressionSyntax Rows)? Selected(ExpressionSyntax made)
    {
        var selector = made.Parent as LambdaExpressionSyntax ?? made;
        if (selector.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 1 } select } ||
            select.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" } source)
        {
            return null;
        }

        if (selector is not SimpleLambdaExpressionSyntax lambda)
        {
            return selector is MemberAccessExpressionSyntax ? (select, source.Expression) : null;
        }

        if (made is not InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } given } || given[0].NameColon is not null)
        {
            return null;
        }

        return given[0].Expression is IdentifierNameSyntax row && Same(row.Identifier, lambda.Parameter.Identifier.ValueText)
            ? (select, source.Expression)
            : (select, select.ReplaceNode(made, given[0].Expression));
    }

    // Whether the aggregate's own Create takes what each was made of, so the generated entry takes many of them.
    private static bool TakesMany(
        MemberAccessExpressionSyntax node, ExpressionSyntax made, InvocationExpressionSyntax select, SemanticModel model, CancellationToken cancellationToken)
    {
        var row = made is InvocationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } given }
            ? model.GetTypeInfo(given[0].Expression, cancellationToken).Type
            : ElementOf(model.GetTypeInfo(((MemberAccessExpressionSyntax)select.Expression).Expression, cancellationToken).Type);
        return row is not null &&
               model.GetSymbolInfo(node.Expression, cancellationToken).Symbol is INamedTypeSymbol aggregate &&
               aggregate.GetMembers(CreateName).OfType<IMethodSymbol>().Any(m =>
                   m is { IsStatic: true, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 1 } &&
                   SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, row));
    }

    private static ITypeSymbol? ElementOf(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } rows => rows.TypeArguments[0],
        _ => type?.AllInterfaces.FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0],
    };

    // `X.Create(r)` in place of `X.New(r)`, when it binds with the token its save was given; null when it does not.
    private static InvocationExpressionSyntax? One(MemberAccessExpressionSyntax node, InvocationExpressionSyntax made, ExpressionSyntax? token, SemanticModel model)
    {
        var entry = Entry(node, token is null ? made.ArgumentList.Arguments : made.ArgumentList.Arguments.Append(Token(token)));
        return model.GetSpeculativeSymbolInfo(made.SpanStart, entry, SpeculativeBindingOption.BindAsExpression).Symbol is IMethodSymbol
        {
            ReturnType: INamedTypeSymbol { Name: "Task", TypeArguments.Length: 1 },
        }
            ? entry
            : null;
    }

    private static InvocationExpressionSyntax Entry(MemberAccessExpressionSyntax node, IEnumerable<ArgumentSyntax> arguments)
    {
        var commas = new List<ArgumentSyntax>(arguments);
        return SyntaxFactory.InvocationExpression(
            node.WithoutTrivia().WithName(SyntaxFactory.IdentifierName(CreateName)),
            SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(
                commas, Enumerable.Repeat(SyntaxFactory.Token(SyntaxKind.CommaToken).WithTrailingTrivia(SyntaxFactory.Space), commas.Count - 1))));
    }

    private static ArgumentSyntax Token(ExpressionSyntax token) =>
        SyntaxFactory.Argument(
            SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(TokenName)).WithTrailingTrivia(SyntaxFactory.Space), default, token.WithoutTrivia());

    // The token `….Save(…)` is given, and whether it is a save of its own: one on a context of the caller's (db:) is not.
    private static (ExpressionSyntax? Token, bool Saves) TokenOf(InvocationExpressionSyntax save)
    {
        if (save.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Save" })
        {
            return (null, false);
        }

        return save.ArgumentList.Arguments switch
        {
            { Count: 0 } => (null, true),
            { Count: 1 } given when given[0].NameColon is { } name && Same(name.Name.Identifier, TokenName) => (given[0].Expression, true),
            _ => (null, false),
        };
    }

    private static StatementSyntax? Next(StatementSyntax statement) =>
        statement.Parent is BlockSyntax block && block.Statements.IndexOf(statement) is var at && at + 1 < block.Statements.Count
            ? block.Statements[at + 1]
            : null;

    private static InvocationExpressionSyntax? Awaited(StatementSyntax statement) =>
        statement is ExpressionStatementSyntax { Expression: AwaitExpressionSyntax { Expression: InvocationExpressionSyntax call } } ? call : null;

    // The declaration of the context, when the block makes it and names it nowhere but in it, the AddRange and the save.
    private static LocalDeclarationStatementSyntax? MadeForThis(StatementSyntax staged, string context) =>
        staged.Parent is BlockSyntax block &&
        block.DescendantNodes().OfType<IdentifierNameSyntax>().Count(name => Same(name.Identifier, context)) == 2
            ? block.Statements.OfType<LocalDeclarationStatementSyntax>()
                .FirstOrDefault(d => d.Declaration.Variables.Count == 1 && Same(d.Declaration.Variables[0].Identifier, context))
            : null;

    private static SyntaxToken Leftmost(ExpressionSyntax expression) => expression switch
    {
        MemberAccessExpressionSyntax access => Leftmost(access.Expression),
        InvocationExpressionSyntax call => Leftmost(call.Expression),
        IdentifierNameSyntax name => name.Identifier,
        _ => default,
    };

    private static bool Same(SyntaxToken token, string name) => string.Equals(token.ValueText, name, StringComparison.Ordinal);
}
