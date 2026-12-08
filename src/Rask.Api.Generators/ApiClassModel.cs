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

/// <summary>One input property of an <c>Api</c> class.</summary>
/// <param name="Property">The property's name.</param>
/// <param name="WireName">The key it travels under: the route token, the query key, or the JSON member.</param>
/// <param name="Binding">Where it comes from: <see cref="ApiBinding.Route" />, <see cref="ApiBinding.Query" /> or <see cref="ApiBinding.Member" />.</param>
/// <param name="Fqn">Its declared type.</param>
/// <param name="Type">Its wire shape, for the JSON body and the client.</param>
/// <param name="Element">The type a value read from the address parses into (the element of a list).</param>
/// <param name="Parse">The C# condition that parses <c>__t</c> into <c>__v</c>, for an address value.</param>
/// <param name="Many">Whether it is a list, read from a repeated query key.</param>
/// <param name="Optional">Whether a client may leave it out.</param>
internal sealed record ApiInputModel(
    string Property,
    string WireName,
    ApiBinding Binding,
    string Fqn,
    WireType Type,
    string? Element,
    string? Parse,
    bool Many,
    bool Optional);
