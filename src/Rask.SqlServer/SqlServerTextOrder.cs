using Rask.Data;

namespace Rask.SqlServer;

/// <summary>
///     How a <c>UseRaskSqlServer</c> context orders text in the app's language without migrating a column: the language's
///     collation, written into every text <c>ORDER BY</c> unless the database already compares by it.
/// </summary>
/// <remarks>
///     <para>
///         A database made before keeps its columns' collations — rebuilding every index of every text column is the
///         heavy migration this avoids until the move to PostgreSQL. So the <c>ORDER BY</c> says the order instead:
///         <c>ORDER BY [d].[Name] COLLATE Hungarian_100_CI_AS_SC</c> (<see cref="RaskSqlServerQuerySqlGenerator" />).
///         Equality, <c>LIKE</c> and a unique index still compare by the database's own collation.
///     </para>
///     <para>
///         A database whose default collation is the language's already (<see cref="TextCollation.IsOrderedBy" />, read
///         once per connection string as the options are built) needs no <c>COLLATE</c>, and gets none: an index on the
///         column then serves the <c>ORDER BY</c>. A database Rask creates is created in the language's collation.
///     </para>
/// </remarks>
/// <param name="culture">The app's language, as a BCP&#160;47 tag.</param>
/// <param name="ordersByCollation">Whether a text <c>ORDER BY</c> gets the language's <c>COLLATE</c>.</param>
internal sealed class SqlServerTextOrder(string culture, bool ordersByCollation)
{
    /// <summary>The app's language, as a BCP&#160;47 tag.</summary>
    internal string Culture { get; } = culture;

    /// <summary>The language's SQL Server collation: <c>Hungarian_100_CI_AS_SC</c>.</summary>
    internal string Collation { get; } = TextCollation.For(culture).SqlServerName;

    /// <summary>Whether a text <c>ORDER BY</c> gets <see cref="Collation" />: the database's default is another.</summary>
    internal bool OrdersByCollation { get; } = ordersByCollation;

    /// <summary>The order for <paramref name="culture" /> on a database collated by <paramref name="databaseCollation" />.</summary>
    /// <param name="culture">The app's language.</param>
    /// <param name="databaseCollation">The database's default collation, or null when it could not be read.</param>
    internal static SqlServerTextOrder For(string culture, string? databaseCollation) =>
        new(culture, !TextCollation.For(culture).IsOrderedBy(databaseCollation));
}
