namespace Rask.Data;

/// <summary>
///     A <see cref="References{TTarget}" /> of any target, read for the id it holds — what its column holds
///     (<see cref="ReferencesKeys.AsStored" />).
/// </summary>
internal interface IHeldReference
{
    /// <summary>The referenced row's id, boxed.</summary>
    object? Key { get; }
}
