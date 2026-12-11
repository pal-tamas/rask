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

        return model.GetOperation(lambda, token) as IAnonymousFunctionOperation ??
               model.GetOperation(syntax, token)?.DescendantsAndSelf().OfType<IAnonymousFunctionOperation>()
                   .FirstOrDefault(found => found.Syntax == lambda);
    }

    // `Query(Read)`: a method group is read as the lambda `() => Read()` would be — its body followed as a call from
    // the lambda is, and a receiver it is read off (`Query(_filter.Read)`) keyed as that lambda would key it. A group
    // whose call does not bind (a generated read face in its return type) is known by its candidates that a query can
    // be handed: no parameter, or only a CancellationToken.
    // False when there is no method group to read: the read is not known.
    private static bool ReadMethodGroup(SemanticModel model, InvocationExpressionSyntax syntax, SiteReading reading, CancellationToken token)
    {
        var argument = syntax.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        if (argument is not (SimpleNameSyntax or MemberAccessExpressionSyntax))
        {
            return false;
        }

        var info = model.GetSymbolInfo(argument, token);
        IMethodSymbol[] methods = info.Symbol is IMethodSymbol bound
            ? [bound]
            : info.CandidateSymbols.OfType<IMethodSymbol>().Where(IsReadShaped).ToArray();
        var receiver = argument is MemberAccessExpressionSyntax access ? access.Expression : null;
        var onComponent = receiver is null or ThisExpressionSyntax or BaseExpressionSyntax;
        if (!onComponent && receiver is not null &&
            model.GetSymbolInfo(receiver, token).Symbol is not ITypeSymbol &&
            model.GetOperation(receiver, token) is { } read)
        {
            reading.Walk(read, 0);
        }

        foreach (var method in methods)
        {
            reading.Call(method, onComponent);
        }

        return methods.Length > 0;
    }

    private static bool IsReadShaped(IMethodSymbol method) =>
        method.Parameters.Length == 0 ||
        (method.Parameters.Length == 1 &&
         string.Equals(
             method.Parameters[0].Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
             "global::System.Threading.CancellationToken",
             System.StringComparison.Ordinal));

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
