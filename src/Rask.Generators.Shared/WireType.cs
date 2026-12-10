using System;
using System.Collections.Generic;
using System.Linq;

namespace Rask.Generators.Shared;

/// <summary>The wire shape of one type, as a tree the emitter walks.</summary>
/// <remarks>
///     A value: it holds no symbol, and two shapes are equal when everything the emitter reads off them is. That is
///     what lets a generator carry it across an incremental-pipeline boundary — a shape classified again from an
///     unchanged declaration compares equal, and the output step is served from the cache.
/// </remarks>
internal sealed class WireType : IEquatable<WireType>
{
    /// <summary>What kind of encoding this type gets.</summary>
    public WireKind Kind { get; set; }

    /// <summary>The fully qualified type name, ready to emit.</summary>
    public string Fqn { get; set; } = string.Empty;

    /// <summary>For <see cref="WireKind.Scalar" />: the <c>WireJson</c> reader, or a reader expression.</summary>
    public string? ReadExpression { get; set; }

    /// <summary>For <see cref="WireKind.Scalar" />: how to write the value, with <c>{0}</c> for the value.</summary>
    public string? WriteExpression { get; set; }

    /// <summary>The wrapped shape: a nullable's underlying type, a sequence's element, a map's value.</summary>
    public WireType? Inner { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.Dictionary" />: the shape of a key that is not a string, which makes the map travel as an
    ///     array of <c>{"key":…,"value":…}</c> pairs. Null for a string key, the plain JSON object.
    /// </summary>
    public WireType? Key { get; set; }

    /// <summary>For <see cref="WireKind.Sequence" />: how to rebuild the collection.</summary>
    public SequenceShape Sequence { get; set; }

    /// <summary>For <see cref="WireKind.Object" />: whether the type is a reference type. Null means it is not.</summary>
    public bool? IsReference { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.Object" />: the simple name a declaration of this shape takes, for a generated
    ///     model another generator emits, which this compilation cannot see (see <see cref="GeneratedModelShape" />).
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.Object" /> and <see cref="WireKind.OneValue" />: a <c>Rask.Data</c> value object,
    ///     which the reader rebuilds through its generated <c>Create</c> inside a loading scope — unchecked, as a row is
    ///     loaded.
    /// </summary>
    public bool ValueObject { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.OneValue" />: a value object declared from <c>Moment</c>, which travels as the UTC
    ///     instant it holds — <c>"2026-10-25T00:30:00Z"</c> — not as its wall-clock <c>Value</c>, so the hour the clock
    ///     shows twice in autumn survives the trip.
    /// </summary>
    public bool Moment { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.OneValue" /> and <see cref="WireKind.Object" />: how the reader makes the value when it
    ///     is neither <c>new</c> nor the generated <c>Create</c> — the name of a public static method of the type that takes
    ///     the parts in order (<c>Currency.Of(code)</c>, <c>Pricing.Restore(…)</c>), or the empty string for the type's own
    ///     constructor, still asked as a value is (<c>DateRange</c> itself, which has no <c>Create</c>).
    /// </summary>
    public string? Maker { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.Object" />: an entity's data face — written, never read here. The real aggregate has no
    ///     public way in, so its reader refuses; a browser reads the same wire into its own generated data face.
    /// </summary>
    public bool WriteOnly { get; set; }

    /// <summary>
    ///     For <see cref="WireKind.Object" />: the refusals nested in the type (<c>Driver.NameTaken</c>) that can be built from
    ///     their data, each shaped once with the face so a browser can catch the exact type.
    /// </summary>
    public List<WireType> Refusals { get; } = new();

    /// <summary>Whether the type is a value object declared from <c>Password</c>: input only, never written outward.</summary>
    public bool Password { get; set; }

    /// <summary>For a data face: the members left off because the wire cannot carry them, each with its reason.</summary>
    public List<string> Dropped { get; } = new();

    /// <summary>Whether this shape, or anything inside it, is a <c>Password</c>.</summary>
    public bool ContainsPassword =>
        Password || (Inner?.ContainsPassword ?? false) || (Key?.ContainsPassword ?? false) || Members.Any(m => m.Type.ContainsPassword);

    /// <summary>Every member a data face inside this shape left off, with its reason.</summary>
    public IEnumerable<string> AllDropped =>
        Dropped.Concat(Inner?.AllDropped ?? []).Concat(Key?.AllDropped ?? []).Concat(Members.SelectMany(m => m.Type.AllDropped));

    /// <summary>For <see cref="WireKind.Unsupported" />: the RASK id that reports it, or null for the general RASK053.</summary>
    public string? DiagnosticId { get; set; }

    /// <summary>Whether a value of this shape can be null, and so needs null handling on both sides.</summary>
    public bool IsReferenceType => IsReference == true;

    /// <summary>For <see cref="WireKind.Object" />: the properties, in declaration order.</summary>
    public List<WireMember> Members { get; } = new();

    /// <summary>
    ///     For <see cref="WireKind.Object" />: the constructor parameter names, in order, when the type is
    ///     built by constructor. Null when it is built with an object initializer.
    /// </summary>
    public List<string>? ConstructorParameters { get; set; }

    /// <summary>For <see cref="WireKind.Unsupported" />: what has no encoding, in the diagnostic's words.</summary>
    public string? Reason { get; set; }

    /// <summary>True when this shape, or anything inside it, carries a file.</summary>
    public bool ContainsFile =>
        Kind == WireKind.File
        || (Inner?.ContainsFile ?? false) || (Key?.ContainsFile ?? false)
        || Members.Any(m => m.Type.ContainsFile);

    /// <inheritdoc />
    public bool Equals(WireType? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (Kind == other.Kind
                && string.Equals(Fqn, other.Fqn, StringComparison.Ordinal)
                && string.Equals(ReadExpression, other.ReadExpression, StringComparison.Ordinal)
                && string.Equals(WriteExpression, other.WriteExpression, StringComparison.Ordinal)
                && Equals(Inner, other.Inner)
                && Equals(Key, other.Key)
                && Sequence == other.Sequence
                && IsReference == other.IsReference
                && ValueObject == other.ValueObject
                && Moment == other.Moment
                && string.Equals(Name, other.Name, StringComparison.Ordinal)
                && string.Equals(Reason, other.Reason, StringComparison.Ordinal)
                && string.Equals(Maker, other.Maker, StringComparison.Ordinal)
                && string.Equals(DiagnosticId, other.DiagnosticId, StringComparison.Ordinal)
                && WriteOnly == other.WriteOnly
                && Password == other.Password
                && Dropped.SequenceEqual(other.Dropped, StringComparer.Ordinal)
                && Refusals.SequenceEqual(other.Refusals)
                && Members.SequenceEqual(other.Members)
                && (ConstructorParameters is null
                    ? other.ConstructorParameters is null
                    : other.ConstructorParameters is not null
                      && ConstructorParameters.SequenceEqual(other.ConstructorParameters, StringComparer.Ordinal))));

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as WireType);

    /// <inheritdoc />
    public override int GetHashCode() =>
        unchecked(((int)Kind * 397) ^ StringComparer.Ordinal.GetHashCode(Fqn) ^ (Members.Count * 31));
}
