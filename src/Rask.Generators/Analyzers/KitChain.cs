using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Analyzers;

/// <summary>A chain of the kit's as it is written: <c>Ui.Field.Bind(() =&gt; r.Company).Class("wide")[…]</c>.</summary>
internal static class KitChain
{
    // What a field may hold beside a control.
    private static readonly ImmutableArray<string> Words = ["FieldLabel", "FieldDescription", "FieldError"];

    /// <summary>The member a <c>Bind</c> names; null for one handed over as an expression.</summary>
    internal static string? Member(InvocationExpressionSyntax bind) =>
        (bind.ArgumentList.Arguments.FirstOrDefault()?.Expression as LambdaExpressionSyntax)?.Body switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            IdentifierNameSyntax name => name.Identifier.ValueText,
            _ => null,
        };

    /// <summary>Whether what a field holds has a control in it, or something that may be one.</summary>
    internal static bool HoldsControl(BracketedArgumentListSyntax? children) =>
        children is not null && !children.Arguments.All(static a => IsWords(a.Expression));

    // What follows the Bind in its chain: the names of its steps, and the children, which end it.
    internal static (ImmutableArray<string> Steps, BracketedArgumentListSyntax? Children) Rest(ExpressionSyntax at)
    {
        var steps = ImmutableArray.CreateBuilder<string>();
        while (true)
        {
            switch (at.Parent)
            {
                case MemberAccessExpressionSyntax access when access.Expression == at:
                    steps.Add(access.Name.Identifier.ValueText);
                    at = access;
                    break;
                case InvocationExpressionSyntax call when call.Expression == at:
                    at = call;
                    break;
                case ElementAccessExpressionSyntax held when held.Expression == at:
                    return (steps.ToImmutable(), held.ArgumentList);
                default:
                    return (steps.ToImmutable(), null);
            }
        }
    }

    // `Ui.FieldLabel["Company"]`, `Ui.FieldDescription.Class("…")["…"]`, a text: a part that is no control. Anything not known to be one is.
    private static bool IsWords(ExpressionSyntax part)
    {
        for (var at = part; ;)
        {
            switch (at)
            {
                case LiteralExpressionSyntax or InterpolatedStringExpressionSyntax:
                    return true;
                case ElementAccessExpressionSyntax held:
                    at = held.Expression;
                    break;
                case InvocationExpressionSyntax call:
                    at = call.Expression;
                    break;
                case MemberAccessExpressionSyntax access when Words.Contains(access.Name.Identifier.ValueText, System.StringComparer.Ordinal):
                    return true;
                case MemberAccessExpressionSyntax access:
                    at = access.Expression;
                    break;
                default:
                    return false;
            }
        }
    }
}
