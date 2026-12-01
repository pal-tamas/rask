namespace Rask.Batteries.Generators;

/// <summary>Who produces the key of a row inserted without one. See <see cref="PropertyWrites.KeySourceOf" />.</summary>
internal enum KeySource
{
    None,
    Caller,
    Store,
    Guid,
}
