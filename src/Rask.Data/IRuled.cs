namespace Rask.Data;

/// <summary>
///     An entity's own hooks — <c>Saving()</c>, <c>Creating()</c>, <c>Updating(changed)</c> and <c>Deleting()</c> — reached
///     by the save that asks them (<see cref="GeneratedDomainRules" />, <see cref="DomainValidation" />).
/// </summary>
internal interface IRuled
{
    /// <summary>What the entity's <c>Saving()</c> yields.</summary>
    IAsyncEnumerable<Problem> Saving();

    /// <summary>What the entity's <c>Creating()</c> yields.</summary>
    IAsyncEnumerable<Problem> Creating();

    /// <summary>What the entity's <c>Updating(changed)</c> yields.</summary>
    IAsyncEnumerable<Problem> Updating(Changes changed);

    /// <summary>What the entity's <c>Deleting()</c> yields.</summary>
    IAsyncEnumerable<Problem> Deleting();
}
