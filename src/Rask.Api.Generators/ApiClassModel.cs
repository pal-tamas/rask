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
    SymbolLocation? At,
    EquatableArray<ApiDiagnostic> Diagnostics)
{
    /// <summary>Whether it was described without an error, so a handler and a client method are emitted for it.</summary>
    public bool Valid { get; init; }

    public int SuccessStatus => Operation switch
    {
        "Create" => 201,
        _ when Result is null => 204,
        _ => 200,
    };
}
