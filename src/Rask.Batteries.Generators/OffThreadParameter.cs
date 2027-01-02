using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>One parameter of an <c>[OffThread]</c> method, as its interceptor, carrier and contract repeat it.</summary>
/// <param name="Name">The parameter's name, escaped: <c>@workbook</c>.</param>
/// <param name="Property">The carrier's property for it, and the field a refusal names: <c>Workbook</c>.</param>
/// <param name="WireName">Its name in the call's JSON: <c>workbook</c>.</param>
/// <param name="Type">Its type as a signature writes it, from the root, nullability included.</param>
/// <param name="ServiceType">For a service, its type as <c>typeof</c> takes it; otherwise null.</param>
/// <param name="Role">Carried, a worker service, or the call's cancellation.</param>
/// <param name="Wire">For a carried parameter, its wire shape; null when it has none (the method's problem says so).</param>
/// <param name="Required">A reference declared without <c>?</c>: a call that leaves it null is refused.</param>
internal sealed record OffThreadParameter(
    string Name,
    string Property,
    string WireName,
    string Type,
    string? ServiceType,
    OffThreadRole Role,
    WireType? Wire,
    bool Required)
{
    /// <summary>
    ///     Whether the page's validator is asked about it before the call leaves: a record or a class the method is given,
    ///     whose rules the page has — not a number, a string or a byte array.
    /// </summary>
    public bool Validated => Role == OffThreadRole.Carried && Wire is { Kind: WireKind.Object };
}
