namespace Rask.Values;

/// <summary>
///     A value no two rows hold, wherever it is held: <c>public sealed partial record UserName(string Value) : Text(Value),
///     IUnique;</c> — every property of an aggregate or one of its children that holds it gets the unique index, across every
///     tenant. <see cref="IUnique{T1}" /> and its siblings say what it is unique within.
/// </summary>
/// <remarks>
///     A save that breaks it is refused under the field with the strings catalog's sentence of the [Display] names; a
///     null never clashes. A condition — unique among some rows only — is <see cref="IUniqueWhen{TEntity}" />.
/// </remarks>
#pragma warning disable CA1040 // a marker: the generator reads it off the value object's type
public interface IUnique;
#pragma warning restore CA1040
