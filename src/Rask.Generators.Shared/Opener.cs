using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     One call of a protected base write in an aggregate, and the method it is made in — for a public one, the opener that
///     is the write's entry: <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>,
///     <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c>.
/// </summary>
/// <param name="Method">The method the call is made in.</param>
/// <param name="Kind">Whether it hands the base a draft or a build.</param>
/// <param name="Draft">The draft's static type, or null for a build — and for a call read without a semantic model.</param>
/// <param name="DefaultRequest">Whether the draft, or what a build is made of, is the generated <c>CreateRequest</c> / <c>UpdateRequest</c>.</param>
/// <param name="Call">The base call, where a diagnostic about the draft points when its type is not the app's own.</param>
internal sealed record Opener(IMethodSymbol Method, OpenerKind Kind, ITypeSymbol? Draft, bool DefaultRequest, InvocationExpressionSyntax Call)
{
    /// <summary>Whether it writes onto a stored aggregate (<c>base.Update</c>) rather than building one.</summary>
    public bool Update => !Method.IsStatic && OpenerShape.IsBaseUpdate(Call);
}
