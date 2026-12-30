namespace Rask.Values;

/// <summary>
///     A range no two rows share a moment of, wherever it is held:
///     <c>public sealed partial record Booking(DateTime From, DateTime? To) : Range(From, To), Exclusive;</c> — every property
///     of an aggregate or one of its children that holds it gets the rule, across every tenant. <see cref="Exclusive{T1}" />
///     and its siblings say what two rows must share to conflict.
/// </summary>
/// <remarks>
///     <para>
///         A <c>Range</c> is half-open, <c>[start, end)</c>: one ending at 10:00 and one starting at 10:00 are neighbours, a
///         null end is open, and an empty range (start = end) conflicts with nothing. A <see cref="DateRange" /> is whole
///         days, <c>[from, to]</c>: two sharing a day overlap. An archived row keeps its range.
///     </para>
///     <para>
///         The database holds it — PostgreSQL as an exclusion constraint, SQL Server and SQLite as triggers — and a save
///         that breaks it is refused under the field naming the row it overlaps (the catalog's <c>ValidationOverlapsWith</c>),
///         or with <c>ValidationOverlaps</c> when that row cannot be found. A condition — among
///         some rows only — is <see cref="ExclusiveWhen{TEntity}" />.
///     </para>
///     <para>
///         A row whose key holds a null conflicts with nothing. The rule is written by the migrations of
///         <c>UseRaskSqlite</c>, <c>UseRaskSqlServer</c> and <c>UseRaskPostgres</c>: through a plain <c>UseSqlite</c>,
///         <c>UseSqlServer</c> or <c>UseNpgsql</c> the app refuses to start, naming the entity, rather than accept overlaps.
///         Adding the rule to a table that has rows is a migration of its own; PostgreSQL refuses it while two stored rows
///         overlap, and SQL Server and SQLite do not look at stored rows, so find the overlaps and clean them first.
///     </para>
/// </remarks>
#pragma warning disable CA1040 // a marker: the generator reads it off the range's type
public interface Exclusive;
#pragma warning restore CA1040
