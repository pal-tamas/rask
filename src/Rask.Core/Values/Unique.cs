namespace Rask.Values;

/// <summary>
///     A value no two rows hold, wherever it is held: <c>public sealed partial record UserName(string Value) : Text(Value),
///     Unique;</c> — every property of an aggregate or one of its children that holds it gets the unique index, across every
///     tenant. <see cref="Unique{T1}" /> and its siblings say what it is unique within.
/// </summary>
/// <remarks>
///     <para>
///         A save that breaks it is refused under the field with the strings catalog's sentence of the [Display] names; a
///         null never clashes. Two rows of one save that hold the same value, two parts of one form, are refused under the later
///         row (<c>Parts[3].Name</c>). A condition — unique among some rows only — is <see cref="UniqueWhen{TEntity}" />.
///     </para>
///     <para>
///         The sentence says that the value is taken, never by whom or with what: another tenant's data is not told. A sentence
///         that names the row within the tenant is <see cref="UniqueRefused{THolder}" />.
///     </para>
///     <para>
///         A type held by more than one property gets the index on each of them, so say <c>Unique</c> only when every one should
///         be unique. Where just one should, declare that property's index with <c>HasIndex(…).IsUnique()</c>: RASK325 leaves
///         it alone.
///     </para>
///     <para>
///         Each unique property is also a key of the aggregate's generated <c>FindOrCreate(key…, create)</c> and
///         <c>CreateOrUpdate(key…, create, update)</c>, the tenant aside. A <c>UniqueWhen</c> condition keeps their search
///         among the rows the index holds, and two keys taking the same parameter types are <c>CreateOrUpdateBy{Property}</c>.
///     </para>
/// </remarks>
#pragma warning disable CA1040 // a marker: the generator reads it off the value object's type
public interface Unique;
#pragma warning restore CA1040
