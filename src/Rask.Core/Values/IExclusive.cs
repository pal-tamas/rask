namespace Rask.Values;

/// <summary>
///     A range no two rows share a moment of, wherever it is held:
///     <c>public sealed partial record Booking(DateTime From, DateTime? To) : Range(From, To), IExclusive;</c> — every property
///     of an aggregate or one of its children that holds it gets the rule, across every tenant. <see cref="IExclusive{T1}" />
///     and its siblings say what two rows must share to conflict.
/// </summary>
/// <remarks>
///     <para>
///         A <c>Range</c> is half-open, <c>[start, end)</c>: one ending at 10:00 and one starting at 10:00 are neighbours, a
///         null end is open, and an empty range (start = end) conflicts with nothing. A <see cref="DateRange" /> is whole
///         days, <c>[from, to]</c>: two sharing a day overlap. A soft-deleted row frees its range.
///     </para>
///     <para>
///         The database holds it — PostgreSQL as an exclusion constraint, SQL Server and SQLite as triggers — and a save
///         that breaks it is refused under the field: a form's dry run names the row it overlaps (the catalog's
///         <c>ValidationOverlapsWith</c>), the database's own refusal says <c>ValidationOverlaps</c>. A condition — among
///         some rows only — is <see cref="IExclusiveWhen{TEntity}" />.
///     </para>
/// </remarks>
#pragma warning disable CA1040 // a marker: the generator reads it off the range's type
public interface IExclusive;
#pragma warning restore CA1040
