namespace Rask.Data;

/// <summary>An entity's own <c>Saving()</c>, reached by the save that asks it (<see cref="GeneratedDomainRules.SavingOf" />).</summary>
internal interface IRuled
{
    /// <summary>What the entity's <c>Saving()</c> yields.</summary>
    IAsyncEnumerable<Problem> Saving();
}
