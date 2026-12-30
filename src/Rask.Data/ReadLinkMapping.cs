using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>The references of a <see cref="BelongsToMany{TTarget}" /> on a read face, read from both ends.</summary>
/// <param name="collection">The rows referred to, on the face of the one that refers: <c>Lamps</c>.</param>
/// <param name="targetReadType">The read face of what it refers to: <c>LampRead</c>.</param>
/// <param name="inverse">The rows that refer to one, on the target's face: <c>Masts</c>; null for none.</param>
public sealed class ReadLinkMapping(
    string collection, [DynamicallyAccessedMembers(DataTrimming.Entity)] Type targetReadType, string? inverse)
{
    /// <summary>The rows referred to.</summary>
    public string Collection { get; } = collection;

    /// <summary>The read face of what it refers to.</summary>
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    public Type TargetReadType { get; } = targetReadType;

    /// <summary>The rows that refer to one, on the target's face; null for none.</summary>
    public string? Inverse { get; } = inverse;
}
