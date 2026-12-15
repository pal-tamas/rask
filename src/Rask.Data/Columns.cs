namespace Rask.Data;

/// <summary>
///     The names of the columns Rask writes itself: the stamps a class declares, the <c>Version</c> every aggregate has,
///     <c>ArchivedAt</c>, and the rest — held here rather than as string literals across the framework and an app.
/// </summary>
/// <remarks>
///     A class that declares a stamp reads it as an ordinary property — <c>p.CreatedAt</c> — so an app rarely needs these;
///     a column of Rask's own with no property (a child's position) is read as <c>EF.Property&lt;int&gt;(e, Columns.…)</c>.
/// </remarks>
public static class Columns
{
    /// <summary>When the row was first persisted: a column where the class declares <c>public Moment CreatedAt { get; }</c>.</summary>
    public const string CreatedAt = "CreatedAt";

    /// <summary>When the row was last changed: a column where the class declares <c>public Moment UpdatedAt { get; }</c>.</summary>
    public const string UpdatedAt = "UpdatedAt";

    /// <summary>When the row was archived, or <c>null</c> while it is in use. Added by <see cref="Aggregate{TId}" />.</summary>
    public const string ArchivedAt = "ArchivedAt";

    /// <summary>The optimistic-concurrency token every aggregate has, declared by <see cref="Aggregate{TId}" />.</summary>
    public const string Version = "Version";

    /// <summary>
    ///     A child's place among its siblings in a <see cref="HasMany{TChild}" />, written by each save so they load back
    ///     in the order the aggregate last gave them. Added to the child of every <c>HasMany</c> declared
    ///     <see cref="InOrderBuilderExtensions.InOrder{TAggregate, TChild}" />.
    /// </summary>
    public const string Position = "Position";

    /// <summary>Which tenant owns the row: the column of a table's <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>.</summary>
    public const string TenantId = "TenantId";

    /// <summary>
    ///     <see cref="TenantId" /> with its null folded to <see cref="System.Guid.Empty" />, so a unique index
    ///     can include the tenant without depending on how a provider treats NULL.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Only a table that maps it gets it, and only one does: the accounts table, whose tenant is
    ///         genuinely optional because an administrator belongs to no tenant. Every other tenant-scoped row
    ///         is stamped from the ambient tenant and can never be null.
    ///     </para>
    ///     <para>
    ///         It exists because NULL in a unique index is not portable. SQLite and PostgreSQL treat two NULLs
    ///         as distinct — so any number of administrators could share one address — while SQL Server treats
    ///         them as equal, so only one could. Same schema, three behaviours. Folding the null away means one
    ///         ordinary unique index that behaves identically everywhere.
    ///     </para>
    /// </remarks>
    public const string TenantKey = "TenantKey";
}
