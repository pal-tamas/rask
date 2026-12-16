namespace Rask.Values;

/// <summary>
///     A value no two rows hold across every tenant, on purpose:
///     <c>public sealed partial record PumpHost(string Value) : Text(Value), UniqueAcrossTenants;</c> — a sign-in name, a
///     device's address. On a row that belongs to a tenant a bare <see cref="Unique" /> is RASK323: the scope is said, never
///     left out by accident.
/// </summary>
/// <remarks>
///     A refusal tells the reader only that the value is taken — never whose it is — but that much crosses tenants: say it
///     where the value really is one for everyone.
/// </remarks>
#pragma warning disable CA1040 // a marker: the generator reads it off the value object's type
public interface UniqueAcrossTenants : Unique;
#pragma warning restore CA1040
