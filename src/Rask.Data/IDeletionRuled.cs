namespace Rask.Data;

/// <summary>An aggregate's own <c>DeletionRules()</c>, reached by the delete that asks them (<see cref="GeneratedDomainRules.DeletionRulesOf" />).</summary>
internal interface IDeletionRuled
{
    /// <summary>What the aggregate's <c>DeletionRules()</c> yields.</summary>
    IAsyncEnumerable<Problem> DeletionRules();
}
