namespace Rask.Data;

/// <summary>
///     An aggregate's own <c>Creating()</c>, <c>Updating(changed)</c> and <c>Deleting()</c>, reached by the save that asks
///     them (<see cref="GeneratedDomainRules" />).
/// </summary>
internal interface IAggregateRuled
{
    /// <summary>What the aggregate's <c>Creating()</c> yields.</summary>
    IAsyncEnumerable<Problem> Creating();

    /// <summary>What the aggregate's <c>Updating(changed)</c> yields.</summary>
    IAsyncEnumerable<Problem> Updating(Changes changed);

    /// <summary>What the aggregate's <c>Deleting()</c> yields.</summary>
    IAsyncEnumerable<Problem> Deleting();
}
