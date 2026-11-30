namespace Rask.Data;

/// <summary>An entity's own <c>Rules()</c>, reached by the save that asks them (<see cref="GeneratedDomainRules.RulesOf" />).</summary>
internal interface IRuled
{
    /// <summary>What the entity's <c>Rules()</c> yields.</summary>
    IAsyncEnumerable<Problem> Rules();
}
