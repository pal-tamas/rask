using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     An entity's retired <c>Rules()</c> split by the path each of its rules was about: what asks neither <c>IsNew</c>
///     nor <c>IsChanged(…)</c> stays in <c>Saving()</c>; an <c>if (IsNew)</c> moves to <c>Creating()</c>, an
///     <c>if (!IsNew)</c> to <c>Updating(changed)</c>, and an <c>if (IsChanged(…))</c> to both — to <c>Creating()</c> without
///     the question (a new entity changes everything), to <c>Updating(changed)</c> asked of <c>changed</c>. A retired
///     <c>ChangeRules()</c> keeps its body, every <c>IsChanged(…)</c> in it asked of <c>changed</c> (<see cref="AskedOfChanged" />).
/// </summary>
/// <remarks>
///     Only a top-level <c>if</c> whose condition is a chain of <c>&amp;&amp;</c> moves, and only when what it moves reads no
///     local of the method and neither returns nor ends the sequence; anything else returns <see langword="null" />, and the
///     method is only renamed, its questions left for RASK230.
/// </remarks>
internal sealed class RuleSplit
{
    private readonly List<StatementSyntax> _saving = [];
    private readonly List<StatementSyntax> _creating = [];
    private readonly List<StatementSyntax> _updating = [];
    private readonly List<StatementSyntax> _moved = [];

    private RuleSplit()
    {
    }

    /// <summary>Whether the method asks <c>IsNew</c> or <c>IsChanged(…)</c> anywhere.</summary>
    internal static bool AsksTheSave(MethodDeclarationSyntax method) => method.Body is { } body && Mentions(body);

    /// <summary>The split of <paramref name="method" />, or null when it cannot be made mechanically.</summary>
    internal static RuleSplit? Of(MethodDeclarationSyntax method, SemanticModel model, ISet<string> taken, CancellationToken cancellationToken)
    {
        if (method.Body is not { } body || taken.Contains("Saving") || taken.Contains("Creating") || taken.Contains("Updating") ||
            taken.Contains("ChangeRules") || !AllRetired(body, model, cancellationToken))
        {
            return null;
        }

        var split = new RuleSplit();
        foreach (var statement in body.Statements)
        {
            if (!Mentions(statement))
            {
                split._saving.Add(statement);
            }
            else if (statement is not IfStatementSyntax rule || !split.Place(rule))
            {
                return null;
            }
        }

        return split._moved.TrueForAll(m => Movable(m, model, cancellationToken)) ? split : null;
    }

    /// <summary>
    ///     <paramref name="body" /> with every <c>IsChanged(…)</c> asked of <c>changed</c> — a retired <c>ChangeRules()</c>'s
    ///     body as <c>Updating(changed)</c> keeps it — or null when one of them is the entity's own member, or none is asked.
    /// </summary>
    internal static BlockSyntax? AskedOfChanged(BlockSyntax body, SemanticModel model, CancellationToken cancellationToken)
    {
        var calls = body.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(static i => IsChangedCall(i)).ToList();
        if (calls.Count == 0 || !AllRetired(body, model, cancellationToken))
        {
            return null;
        }

        return body.ReplaceNodes(calls, static (original, _) => Changed(original.ArgumentList.Arguments).WithTriviaFrom(original));
    }

    // Every IsNew and IsChanged the body names binds to nothing — the base no longer has them — so none is a member of the
    // entity's own that only shares the name.
    private static bool AllRetired(SyntaxNode body, SemanticModel model, CancellationToken cancellationToken) =>
        body.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
            .Where(static n => Named(n, "IsNew") || Named(n, "IsChanged"))
            .All(n => model.GetSymbolInfo(n, cancellationToken) is { Symbol: null, CandidateSymbols.IsEmpty: true });

    /// <summary>The hooks the split makes, in place of <paramref name="method" />: Saving(), Creating(), Updating(changed).</summary>
    internal IEnumerable<MemberDeclarationSyntax> Members(MethodDeclarationSyntax method)
    {
        var members = new List<MemberDeclarationSyntax>();
        if (_saving.Count > 0)
        {
            members.Add(RuleOverrideCodeFixProvider.Hook(method, "Saving").WithBody(SyntaxFactory.Block(SyntaxFactory.List(_saving))));
        }

        if (_creating.Count > 0)
        {
            members.Add(Method("Creating()", _creating));
        }

        if (_updating.Count > 0)
        {
            members.Add(Method("Updating(Changes changed)", _updating));
        }

        // The first keeps the method's own leading trivia (its doc comment); each after it is set off by a blank line.
        for (var i = 0; i < members.Count; i++)
        {
            var trivia = i == 0
                ? method.GetLeadingTrivia()
                : SyntaxFactory.TriviaList(SyntaxFactory.EndOfLine("\n"));
            members[i] = members[i].WithLeadingTrivia(trivia).WithAdditionalAnnotations(Formatter.Annotation);
        }

        return members;
    }

    private static MethodDeclarationSyntax Method(string signature, List<StatementSyntax> statements) =>
        ((MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(
            "protected override async IAsyncEnumerable<Problem> " + signature + "\n{\n}\n")!)
        .WithBody(SyntaxFactory.Block(SyntaxFactory.List(statements)));

    // One top-level `if` that asks the save: where it goes, or false when it cannot be moved as it is.
    private bool Place(IfStatementSyntax rule)
    {
        if (Mentions(rule.Statement) || (rule.Else is { } other && Mentions(other.Statement)))
        {
            return false;
        }

        var conditions = Conjuncts(rule.Condition).ToList();
        var asksNew = conditions.Count(static c => IsNew(c));
        var asksStored = conditions.Count(static c => IsStored(c));
        var rest = conditions.Where(static c => !IsNew(c) && !IsStored(c)).ToList();
        if ((asksNew > 0 && asksStored > 0) || rest.Exists(static c => c.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(static n => Named(n, "IsNew"))))
        {
            return false;
        }

        _moved.Add(rule);
        if (rule.Else is { } otherwise)
        {
            if (conditions.Count != 1 || asksNew + asksStored != 1)
            {
                return false;
            }

            (asksNew > 0 ? _creating : _updating).AddRange(Unwrap(rule.Statement));
            (asksNew > 0 ? _updating : _creating).AddRange(Unwrap(otherwise.Statement));
            return true;
        }

        if (asksStored > 0)
        {
            _updating.AddRange(Guarded(rule, rest.Select(Asked)));
            return true;
        }

        // On a new aggregate everything changes: a bare IsChanged(…) is true, and one inside another expression cannot be told.
        var onCreate = rest.Where(static c => !IsChangedCall(c)).ToList();
        if (onCreate.Exists(static c => Mentions(c)))
        {
            return false;
        }

        _creating.AddRange(Guarded(rule, onCreate));
        if (asksNew == 0)
        {
            _updating.AddRange(Guarded(rule, rest.Select(Asked)));
        }

        return true;
    }

    private static IEnumerable<StatementSyntax> Guarded(IfStatementSyntax rule, IEnumerable<ExpressionSyntax> conditions)
    {
        var kept = conditions.ToList();
        return kept.Count == 0
            ? Unwrap(rule.Statement)
            : [rule.WithCondition(SyntaxFactory.ParseExpression(string.Join(" && ", kept.Select(static c => c.ToString())))).WithElse(null)];
    }

    private static IEnumerable<StatementSyntax> Unwrap(StatementSyntax statement) =>
        statement is BlockSyntax block ? (IEnumerable<StatementSyntax>)block.Statements : new[] { statement };

    // IsChanged(…) asked of what Updating(changed) is told.
    private static ExpressionSyntax Asked(ExpressionSyntax condition) =>
        condition.ReplaceNodes(
            condition.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Where(static i => IsChangedCall(i)),
            static (original, _) => Changed(original.ArgumentList.Arguments));

    private static ExpressionSyntax Changed(SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        var members = arguments.Select(static a => a.Expression.ToString()).ToList();
        if (members.Count == 0 || arguments[0].NameColon is { Name.Identifier.ValueText: "except" })
        {
            return SyntaxFactory.ParseExpression("changed.AnyExcept(" + string.Join(", ", members) + ")");
        }

        var any = string.Join(" || ", members.Select(static m => "changed.Has(" + m + ")"));
        return SyntaxFactory.ParseExpression(members.Count == 1 ? any : "(" + any + ")");
    }

    // a && b && (c || d) → a, b, (c || d); the parentheses a chain sits in are looked through.
    private static IEnumerable<ExpressionSyntax> Conjuncts(ExpressionSyntax condition)
    {
        var inner = Unparenthesized(condition);
        if (inner is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression } both)
        {
            return Conjuncts(both.Left).Concat(Conjuncts(both.Right));
        }

        return [condition];
    }

    private static ExpressionSyntax Unparenthesized(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }

    private static bool IsNew(ExpressionSyntax condition) => Reads(Unparenthesized(condition), "IsNew");

    private static bool IsStored(ExpressionSyntax condition) =>
        Unparenthesized(condition) is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } negated && IsNew(negated.Operand);

    private static bool IsChangedCall(ExpressionSyntax expression) =>
        Unparenthesized(expression) is InvocationExpressionSyntax invocation && Reads(invocation.Expression, "IsChanged");

    // `IsNew` or `this.IsNew`.
    private static bool Reads(ExpressionSyntax expression, string name) => expression switch
    {
        IdentifierNameSyntax identifier => Named(identifier, name),
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax identifier } => Named(identifier, name),
        _ => false,
    };

    private static bool Named(IdentifierNameSyntax identifier, string name) =>
        string.Equals(identifier.Identifier.ValueText, name, System.StringComparison.Ordinal) &&
        !(identifier.Parent is MemberAccessExpressionSyntax access && access.Name == identifier && access.Expression is not ThisExpressionSyntax);

    private static bool Mentions(SyntaxNode node) =>
        node.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(static n => Named(n, "IsNew") || Named(n, "IsChanged"));

    // What moves reads nothing the method declared outside it, and neither returns nor ends the sequence of its new hook.
    private static bool Movable(StatementSyntax moved, SemanticModel model, CancellationToken cancellationToken)
    {
        if (moved.DescendantNodes().Any(static n => n is YieldStatementSyntax { RawKind: (int)SyntaxKind.YieldBreakStatement } or ReturnStatementSyntax))
        {
            return false;
        }

        foreach (var identifier in moved.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (model.GetSymbolInfo(identifier, cancellationToken).Symbol is ILocalSymbol local &&
                local.DeclaringSyntaxReferences.Any(r => !moved.Span.Contains(r.Span)))
            {
                return false;
            }
        }

        return true;
    }
}
