using System.Linq;
using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>One <c>Api</c> class, described into values: what its handler, its client method and its OpenAPI entry need.</summary>
internal sealed record ApiClassModel(
    string Key,
    string Name,
    string Fqn,
    string Operation,
    string Verb,
    string Route,
    bool Outside,
    bool Authorized,
    bool Awaits,
    bool TakesToken,
    WireType? Result,
    string? ResultFqn,
    EquatableArray<ApiInputModel> Inputs,
    EquatableArray<string> Produces,
    SymbolLocation? At,
    EquatableArray<ApiDiagnostic> Diagnostics)
{
    /// <summary>Whether its answer is text a client reads as it is: a <c>[Produces]</c> naming no JSON type.</summary>
    public bool AnswersText => Produces.Count > 0 && !Produces.Any(static p => p.EndsWith("json", System.StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether it was described without an error, so a handler and a client method are emitted for it.</summary>
    public bool Valid { get; init; }

    /// <summary>
    ///     A <c>Create</c> made something: 201. Any other operation answers 200 with what it returns, 204 when it returns
    ///     nothing — a <c>Post</c> is an action, not a creation.
    /// </summary>
    public int SuccessStatus => Operation switch
    {
        "Create" => 201,
        _ when Result is null => 204,
        _ => 200,
    };
}
