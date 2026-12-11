namespace Rask.Data;

/// <summary>
///     An entity's own <c>Rules()</c> and <c>ChangeRules()</c>, reached by the save that asks them
///     (<see cref="GeneratedDomainRules.RulesOf" />, <see cref="DomainValidation" />).
/// </summary>
internal interface IRuled
{
    /// <summary>What the entity's <c>Rules()</c> yields.</summary>
    IAsyncEnumerable<Problem> Rules();

    /// <summary>What the entity's <c>ChangeRules()</c> yields.</summary>
    IAsyncEnumerable<Problem> ChangeRules();
}
