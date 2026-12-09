using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>One endpoint, reduced to what a client needs to call it.</summary>
/// <param name="Method">The HTTP method, upper case.</param>
/// <param name="Route">
///     The route template with its constraints stripped — <c>/api/posts/{id}</c>, never
///     <c>/api/posts/{id:int}</c>, because the client substitutes values rather than matching them.
/// </param>
/// <param name="ClientName">The generated client class, e.g. <c>PostsClient</c>.</param>
/// <param name="ClientNamespace">The namespace that class is emitted into.</param>
/// <param name="MethodName">The generated method name.</param>
/// <param name="Parameters">The parameters, in the action's own order.</param>
/// <param name="ResultType">The response's wire shape, or null when the endpoint answers nothing.</param>
/// <param name="ResultFqn">The response type to write in the signature, or null.</param>
/// <param name="DeclaredBy">The action's display name, used in diagnostics.</param>
/// <param name="QueryInBody">
///     An Api class's <c>Query</c>: sent as HTTP <c>QUERY</c> with its query inputs as a JSON body when the address
///     would be longer than <c>ApiCall.MaxAddress</c>.
/// </param>
/// <param name="TextResult">
///     The answer is a string sent as <c>text/plain</c> — an Api class whose <c>[Produces]</c> names no JSON type — read as
///     the text it is rather than as a JSON string.
/// </param>
internal sealed record ApiEndpoint(
    string Method,
    string Route,
    string ClientName,
    string ClientNamespace,
    string MethodName,
    EquatableArray<ApiParameter> Parameters,
    WireType? ResultType,
    string? ResultFqn,
    string DeclaredBy,
    bool QueryInBody = false,
    bool TextResult = false);
