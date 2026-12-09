namespace Rask.Api;

/// <summary>
///     One HTTP API operation, written like a page: its address is its <c>[Route]</c>, its inputs are its properties,
///     and its work is the one operation it declares.
/// </summary>
/// <remarks>
///     <code>
///     [Route("/external/api/eszaf/fuelings/fates")]
///     [Authorize]
///     public sealed partial class FuelingFates(AppDb db) : Api
///     {
///         [QueryParam] public IReadOnlyList&lt;int&gt; Ids { get; set; } = [];
///
///         public Task&lt;IReadOnlyList&lt;Fate&gt;&gt; Query() =&gt; Fate.For(db, Ids);
///     }
///     </code>
///     <para>
///         The operation is one public method, named for what it does: <c>Query()</c> answers <c>GET</c> with
///         <c>200</c>, <c>Create()</c> <c>POST</c> with <c>201</c>, <c>Post()</c> <c>POST</c> as an action with
///         <c>200</c> (or <c>204</c> when it returns nothing), <c>Update()</c> <c>PUT</c> with <c>200</c> (or
///         <c>204</c> when it returns nothing), <c>Delete()</c> <c>DELETE</c> with <c>204</c>. It takes no parameters
///         (a <see cref="CancellationToken" /> at most): a property named after a route token (<c>{Id}</c>) is filled from
///         the address, a <c>[QueryParam]</c> property from the query string, and every other settable property from
///         the JSON body. A value of the wrong type answers <c>422</c> naming the field; a refusal the work throws —
///         <see cref="Conflict" />, <see cref="NotFound" />, <see cref="Forbidden" />, <see cref="UnprocessableContent" />
///         — answers its status as a problem document, and a generated client throws the same refusal back.
///     </para>
///     <para>
///         Nothing maps it: Rask finds the class at compile time. Who may call it is decided by its address — under
///         <c>/external/</c> anyone the API's own <c>[Authorize]</c> lets in; anywhere else only the app's own page, so
///         every other caller is answered <c>404</c>. See <c>docs/api-endpoints.md</c>.
///     </para>
///     <para>
///         The base class carries nothing on purpose: an API is its declaration, and the code that reads its inputs,
///         runs its operation and writes its answer is generated beside it.
///     </para>
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "MA0049:Type name should not match containing namespace", Justification = "The namespace is the package's name and the type its front door (owner, 2026-12-08): `: Api` is how an app declares an API.")]
public class Api
{
    /// <summary>Only a derived API is constructed; Rask makes one per request, with its constructor's services.</summary>
    protected Api()
    {
    }
}
