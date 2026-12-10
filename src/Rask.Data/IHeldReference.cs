namespace Rask.Data;

/// <summary>
///     A <see cref="BelongsTo{TTarget}" /> of any target, read for the id it holds — what its column holds
///     (<see cref="BelongsToKeys.AsStored" />).
/// </summary>
internal interface IHeldReference
{
    /// <summary>The referenced row's id, boxed.</summary>
    object? Key { get; }
}
