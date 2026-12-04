using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators;

// A generator is handed the app's compilation WITHOUT what the generators write, so a query over an aggregate reads
// through members that are not there yet: Note.Where(…), NoteRead. Its lambda then has no return type, Query<T>'s T is
// not inferred and the call does not bind — in every real app, and in no test that writes Where by hand. So a call is
// known as a query by its candidates, its lambda is bound on its own, and a .On<E>() after it by the query it follows.
public sealed partial class QuerySiteGenerator
{
    // Query(…) on Rask.Core.Component: the method it binds to, or — when its lambda does not bind — every candidate.
    private static bool IsQueryCall(SemanticModel model, InvocationExpressionSyntax syntax, CancellationToken token)
    {
        var info = model.GetSymbolInfo(syntax, token);
        return info.Symbol is IMethodSymbol bound
            ? QueryCalls.IsQuery(bound)
            : info.CandidateSymbols.Length > 0 && info.CandidateSymbols.All(static c => c is IMethodSymbol m && QueryCalls.IsQuery(m));
    }

    // The lambda handed to a Query(…), bound whether or not the call itself did.
    private static IAnonymousFunctionOperation? LambdaOf(SemanticModel model, InvocationExpressionSyntax syntax, CancellationToken token)
    {
        if (syntax.ArgumentList.Arguments.FirstOrDefault()?.Expression is not AnonymousFunctionExpressionSyntax lambda)
        {
            return null;
        }

        var operation = model.GetOperation(lambda, token) is { } bound ? QueryCalls.Unwrap(bound) : null;
        while (operation is IDelegateCreationOperation { Target: var target })
        {
            operation = QueryCalls.Unwrap(target);
        }

        return operation as IAnonymousFunctionOperation ??
               model.GetOperation(syntax, token)?.DescendantsAndSelf().OfType<IAnonymousFunctionOperation>()
                   .FirstOrDefault(found => found.Syntax == lambda);
    }

    // The E of `query.On<E>()`: from the method it binds to, or — on a query that did not bind — from its type argument.
    private static ITypeSymbol? EventOfOn(SemanticModel model, InvocationExpressionSyntax syntax, CancellationToken token)
    {
        if (model.GetSymbolInfo(syntax, token).Symbol is IMethodSymbol bound)
        {
            return QueryCalls.IsOn(bound) ? bound.TypeArguments[0] : null;
        }

        return syntax.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "On", TypeArgumentList.Arguments.Count: 1 } name } on &&
               IsQueryChain(model, on.Expression, token)
            ? model.GetTypeInfo(name.TypeArgumentList.Arguments[0], token).Type
            : null;
    }

    // `Query(…)`, or `Query(…).On<A>()` before another `.On<B>()`.
    private static bool IsQueryChain(SemanticModel model, ExpressionSyntax receiver, CancellationToken token) =>
        receiver is InvocationExpressionSyntax call &&
        (IsQueryCall(model, call, token) ||
         (call.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "On" } } on &&
          IsQueryChain(model, on.Expression, token)));
}
