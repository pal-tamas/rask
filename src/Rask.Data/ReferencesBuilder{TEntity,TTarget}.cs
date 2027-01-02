using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The table a <see cref="BelongsToMany{TTarget}" /> is kept in, as <c>b.Reference(m =&gt; m.Lamps)</c> hands it out. Left alone it
///     is <c>mast_lamps</c>, of the two ids and keyed by both.
/// </summary>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Lamp : Aggregate<LampId>;
///
/// public sealed partial class Mast : Aggregate<MastId>
/// {
///     public BelongsToMany<Lamp> Lamps { get; } = [];
///
///     public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Mast> b) =>
///         b.Reference(m => m.Lamps).ToTable("MastLamp", "mastId", "lampId").KeepsRowId("id").Unique("The lamp is on another mast.");
/// }
///     ]]></code>
/// </example>
/// <typeparam name="TEntity">The aggregate that refers.</typeparam>
/// <typeparam name="TTarget">What it refers to.</typeparam>
public sealed class ReferencesBuilder<TEntity, [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>
    where TEntity : class
    where TTarget : class, IEntity
{
    private readonly EntityTypeBuilder _row;

    internal ReferencesBuilder(ModelBuilder model, IMutableEntityType row)
    {
        Row = row;
        _row = model.SharedTypeEntity(row.Name, row.ClrType);
    }

    internal IMutableEntityType Row { get; }

    /// <summary>Keeps it in a table an app has already, whose name is not the one Rask gives it.</summary>
    /// <param name="name">The table.</param>
    /// <param name="ownerColumn">The column of this aggregate's id, where it is not named as the app names a column.</param>
    /// <param name="targetColumn">The column of the id referred to, likewise.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> ToTable(string name, string? ownerColumn = null, string? targetColumn = null)
    {
        _row.ToTable(name);
        Name(BelongsToLinks.Owner, ownerColumn);
        Name(BelongsToLinks.Target, targetColumn);
        return this;
    }

    /// <summary>
    ///     Keeps the id a table's rows had while they had a class of their own: the column stays its key, a new row gets a new one,
    ///     and nothing is migrated. The id is of the kind this aggregate's is, a number or a uuid, and stored as that one is. An id kept
    ///     as text stays the text it is, whatever wrote it: capitals, or no uuid at all.
    /// </summary>
    /// <param name="column">The column of the row's own id, where it is not named as the app names an <c>Id</c>.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> KeepsRowId(string? column = null) =>
        KeepsRowId(Row.FindProperty(BelongsToLinks.Owner)!.ClrType, column);

    /// <summary><see cref="KeepsRowId(string?)" />, for rows whose id is not of the kind this aggregate's is.</summary>
    /// <param name="column">The column of the row's own id, where it is not named as the app names an <c>Id</c>.</param>
    /// <typeparam name="TId">The id's type: <c>int</c>, <c>long</c> or <c>Guid</c>.</typeparam>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> KeepsRowId<[DynamicallyAccessedMembers(DataTrimming.Entity)] TId>(string? column = null)
        where TId : struct =>
        KeepsRowId(typeof(TId), column);

    /// <summary>One <typeparamref name="TEntity" /> a <typeparamref name="TTarget" />: a second that refers to it is refused under the list.</summary>
    /// <param name="message">What the reader is told; left out, that it is already taken.</param>
    /// <param name="indexName">The name of the index, where the table has one the app does not name so.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> Unique(string? message = null, string? indexName = null)
    {
        var index = _row.HasIndex(BelongsToLinks.Target).IsUnique();
        if (indexName is not null)
        {
            index.HasDatabaseName(indexName);
        }

        if (message is not null)
        {
            index.Refused(message);
        }

        return this;
    }

    /// <summary>
    ///     Lets the reference go when the row it names is deleted, rather than refusing the delete: each <typeparamref name="TEntity" />
    ///     that refers to it changes in the same save, its rules asked and its <c>Version</c> moved. The last one of a
    ///     <see cref="BelongsToOneOrMany{TTarget}" /> still refuses.
    /// </summary>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> ClearsOnDelete()
    {
        Row.FindForeignKeys(Row.FindProperty(BelongsToLinks.Target)!).Single().SetAnnotation(ReferenceClearing.Annotation, true);
        return this;
    }

    /// <summary>
    ///     What refuses the delete of a row this refers to, in the app's words. The sentence alone: what the table's key says of a delete
    ///     stays what the app says once for all of them.
    /// </summary>
    /// <param name="message">What the reader is told.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> OnDelete(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Row.FindForeignKeys(Row.FindProperty(BelongsToLinks.Target)!).Single().SetAnnotation(ReferencedDelete.RelationshipAnnotation, message);
        return this;
    }

    private ReferencesBuilder<TEntity, TTarget> KeepsRowId([DynamicallyAccessedMembers(DataTrimming.Entity)] Type type, string? column)
    {
        // A uuid is held as its text: where the column is text, the row is found by what is written there (BelongsToLinks.StoreRowIds).
        var isUuid = NewKeys.Makes(type);
        var id = _row.IndexerProperty(isUuid ? typeof(string) : type, BelongsToLinks.RowId).ValueGeneratedOnAdd();
        DeclaredColumn.As(id, nameof(Entity<int>.Id));
        Name(BelongsToLinks.RowId, column);
        id.HasAnnotation(BelongsToLinks.RowIdAsOwners, type == Row.FindProperty(BelongsToLinks.Owner)!.ClrType);
        if (isUuid)
        {
            id.HasValueGenerator<RowIdGenerator>();
        }

        _row.HasKey(BelongsToLinks.RowId);
        if (Row.FindKey([Row.FindProperty(BelongsToLinks.Owner)!, Row.FindProperty(BelongsToLinks.Target)!]) is { } pair)
        {
            Row.RemoveKey(pair);
        }

        // The pair's key found an aggregate's rows; without it, its own index does.
        _row.HasIndex(BelongsToLinks.Owner);
        return this;
    }

    private void Name(string property, string? column)
    {
        if (column is not null)
        {
            _row.IndexerProperty(Row.FindProperty(property)!.ClrType, property).HasColumnName(column);
        }
    }
}
