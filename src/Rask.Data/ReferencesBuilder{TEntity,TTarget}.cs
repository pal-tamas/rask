using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The table a <see cref="BelongsToMany{TTarget}" /> is kept in, as <c>b.Reference(t =&gt; t.Pistols)</c> hands it out. Left alone it
///     is <c>TankPistols</c>, of the two ids and keyed by both.
/// </summary>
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

    /// <summary>Keeps it in a table an app has already: its name, and those of its two columns.</summary>
    /// <param name="name">The table.</param>
    /// <param name="ownerColumn">The column of this aggregate's id.</param>
    /// <param name="targetColumn">The column of the id referred to.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> ToTable(string name, string ownerColumn, string targetColumn)
    {
        _row.ToTable(name);
        _row.IndexerProperty(Row.FindProperty(BelongsToLinks.Owner)!.ClrType, BelongsToLinks.Owner).HasColumnName(ownerColumn);
        _row.IndexerProperty(Row.FindProperty(BelongsToLinks.Target)!.ClrType, BelongsToLinks.Target).HasColumnName(targetColumn);
        return this;
    }

    /// <summary>
    ///     Keeps the id a table's rows had while they had a class of their own: the column stays its key, a new row gets a new one,
    ///     and nothing is migrated.
    /// </summary>
    /// <param name="column">The column of the row's own id.</param>
    /// <param name="textType">
    ///     The column's type where it holds the id as text, <c>nvarchar(1000)</c>: an id is then read and compared as it is written
    ///     there, and a new one is lower case with dashes. Left out for a column of the database's own type for an id.
    /// </param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> KeepsRowId(string column, string? textType = null)
    {
        if (textType is null)
        {
            _row.IndexerProperty<Guid>(BelongsToLinks.RowId).HasColumnName(column).ValueGeneratedOnAdd();
        }
        else
        {
            _row.IndexerProperty<string>(BelongsToLinks.RowId).HasColumnName(column).HasColumnType(textType).HasValueGenerator<TextRowId>().ValueGeneratedOnAdd();
        }

        _row.HasKey(BelongsToLinks.RowId);
        if (Row.FindKey([Row.FindProperty(BelongsToLinks.Owner)!, Row.FindProperty(BelongsToLinks.Target)!]) is { } pair)
        {
            Row.RemoveKey(pair);
        }

        return this;
    }

    /// <summary>One <typeparamref name="TEntity" /> a <typeparamref name="TTarget" />: a second that refers to it is refused with <paramref name="message" />.</summary>
    /// <param name="message">What the reader is told, under the list.</param>
    /// <param name="indexName">The name of the index, where the table has one.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> Unique(string message, string? indexName = null)
    {
        var index = _row.HasIndex(BelongsToLinks.Target).IsUnique();
        if (indexName is not null)
        {
            index.HasDatabaseName(indexName);
        }

        index.Refused(message);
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

    /// <summary>What refuses the delete of a row this refers to, in the app's words.</summary>
    /// <param name="message">What the reader is told.</param>
    /// <returns>This builder.</returns>
    public ReferencesBuilder<TEntity, TTarget> OnDelete(string message)
    {
        var key = Row.FindForeignKeys(Row.FindProperty(BelongsToLinks.Target)!).Single();
        _row.HasOne(typeof(TTarget)).WithMany().HasForeignKey(key.Properties[0].Name).OnDelete(DeleteBehavior.NoAction, message);
        return this;
    }
}
