using System;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators;

/// <summary>
///     Whether an aggregate's delete rule is QUERY-SHAPED — its body nothing but
///     <c>yield return Problem.When(() =&gt; HeldBy != null, "…");</c> statements, each message free of the aggregate's own
///     members — so Rask can ask it of many rows in one SQL query instead of loading each.
/// </summary>
internal static class QueryShapedRulesShape
{
    /// <summary>The names the delete rule has gone by: the override the generator and the analyzer look for.</summary>
    internal static readonly string[] DeleteRuleNames = ["Deleting", "DeletionRules"];

    /// <summary>
    ///     Whether <paramref name="declaration" /> — an override of the delete rule — says nothing but
    ///     <c>Problem.When(() =&gt; …, message)</c>, read in <paramref name="model" />.
    /// </summary>
    internal static bool IsQueryShaped(MethodDeclarationSyntax declaration, SemanticModel model, CancellationToken cancellationToken)
    {
        if (declaration.Body is not { Statements.Count: > 0 } body)
        {
            return false;
        }

        for (var i = 0; i < body.Statements.Count; i++)
        {
            var statement = body.Statements[i];
            if (statement.IsKind(SyntaxKind.YieldBreakStatement) && i == body.Statements.Count - 1 && i > 0)
            {
                continue;
            }

            if (statement is not YieldStatementSyntax { Expression: InvocationExpressionSyntax invocation } yielded ||
                !yielded.IsKind(SyntaxKind.YieldReturnStatement) ||
                !IsWhen(invocation, model, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    // Problem.When(() => condition, message): a lambda of no parameters, and words that read nothing of the aggregate.
    private static bool IsWhen(InvocationExpressionSyntax invocation, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol { Name: "When", IsStatic: true } when &&
        string.Equals(when.ContainingType?.ToDisplayString(), "Rask.Values.Problem", StringComparison.Ordinal) &&
        invocation.ArgumentList.Arguments.Count == 2 &&
        invocation.ArgumentList.Arguments[0].Expression is ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0 } &&
        !ReadsTheAggregate(invocation.ArgumentList.Arguments[1].Expression, model, cancellationToken);

    // The message is read off a blank aggregate when many rows are asked: it may name constants and statics, not the row —
    // no `this`, no `base`, and no instance member reached without a receiver (which is `this`).
    private static bool ReadsTheAggregate(ExpressionSyntax message, SemanticModel model, CancellationToken cancellationToken) =>
        !model.GetConstantValue(message, cancellationToken).HasValue &&
        message.DescendantNodesAndSelf(static node => !IsNameOf(node)).Any(node =>
            node is ThisExpressionSyntax or BaseExpressionSyntax ||
            (node is IdentifierNameSyntax name && !IsAccessedOnAReceiver(name) &&
             model.GetSymbolInfo(name, cancellationToken).Symbol is
                 (IFieldSymbol or IPropertySymbol or IEventSymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary })
                 and { IsStatic: false, ContainingType.TypeKind: TypeKind.Class }));

    // nameof(Lines) names a member and reads none.
    private static bool IsNameOf(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };

    private static bool IsAccessedOnAReceiver(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
}
