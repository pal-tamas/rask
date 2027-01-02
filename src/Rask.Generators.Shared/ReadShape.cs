using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators;

namespace Rask.Generators.Shared;

/// <summary>Everything the read face of one entity is made of.</summary>
/// <remarks>
/// Strings and equatable arrays only: an incremental generator that carries an <c>ISymbol</c> between steps
/// keeps a whole compilation alive and never hits its cache.
/// </remarks>
/// <param name="Name">The face's simple name — <c>OrderRead</c>.</param>
/// <param name="FullyQualifiedName">The face's fully-qualified name — <c>global::Shop.OrderRead</c>.</param>
/// <param name="Namespace">The namespace it is emitted into, empty for the global one.</param>
/// <param name="SourceName">The write type's simple name — <c>Order</c>.</param>
/// <param name="SourceTypeName">The write type it reads — <c>global::Shop.Order</c>.</param>
/// <param name="Accessibility">The write type's accessibility, which the face takes.</param>
/// <param name="TableName">The table the convention derives, overridden at runtime by the write model.</param>
/// <param name="IdTypeName">The key's fully-qualified type.</param>
/// <param name="IsAggregate">Whether the source is an aggregate root rather than a child.</param>
/// <param name="Members">The primitive columns, in the order they are emitted.</param>
/// <param name="References">The ids that might be references, for the emit pass to resolve.</param>
/// <param name="Children">The child collections.</param>
/// <param name="ValueCollections">The collections of values: tags, stops.</param>
/// <param name="Relationships">The relationships its own <c>Configure</c> declares, which win over a guess from an id's name.</param>
/// <param name="Location">Where the entity is declared, for a diagnostic to point at.</param>
internal sealed record ReadShape(
    string Name,
    string FullyQualifiedName,
    string Namespace,
    string SourceName,
    string SourceTypeName,
    string Accessibility,
    string TableName,
    string IdTypeName,
    bool IsAggregate,
    EquatableArray<ReadMember> Members,
    EquatableArray<ReadReference> References,
    EquatableArray<ReadChildCollection> Children,
    EquatableArray<ReadValueCollection> ValueCollections,
    EquatableArray<ReadRelationship> Relationships,
    SymbolLocation? Location)
{
    /// <summary>The expression-bodied getters a query reads as their bodies, which the face carries too.</summary>
    public EquatableArray<ReadGetter> Getters { get; init; } = new([]);

    /// <summary>
    ///     Whether the source is an archivable aggregate that opens both <c>Archive()</c> and <c>Restore()</c>, so it gets the
    ///     generated <c>Archive</c> / <c>Restore</c> and its face is an <c>IArchivableRow</c> a list row's menu archives and restores.
    /// </summary>
    public bool Archives { get; init; }

    /// <summary>Whether the source is an aggregate with a public <c>Delete()</c>.</summary>
    public bool Deletable { get; init; }

    /// <summary>Whether the source declares an <c>ArchivedAt</c>, so its reads take <c>Archived()</c> and <c>WithArchived()</c>.</summary>
    public bool Archivable { get; init; }

    /// <summary>Whether the source has a <c>Version</c>, which its <c>Archive</c> and <c>Restore</c> take.</summary>
    public bool Versioned { get; init; }

    /// <summary>
    ///     The <c>HasOne</c> and <c>BelongsToThrough</c> it declares: one row of another entity each, read through a path
    ///     found at emit.
    /// </summary>
    public EquatableArray<ReadHasOne> HasOne { get; init; } = new([]);

    /// <summary>The lists of references it declares (<c>BelongsToMany</c>), in source order.</summary>
    public EquatableArray<ReadLink> Links { get; init; } = new([]);

    /// <summary>
    ///     The foreign keys a unique index of its own <c>Configure</c> covers alone, and the lists of references that say <c>Unique()</c>:
    ///     one row at most names a row by them.
    /// </summary>
    public EquatableArray<string> UniqueKeys { get; init; } = new([]);
}
