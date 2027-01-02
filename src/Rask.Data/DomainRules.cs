namespace Rask.Data;

/// <summary>What one entity type is asked before a save writes it: see <see cref="GeneratedDomainRules" />.</summary>
/// <param name="Saving">Its <c>Saving()</c>, or null when it overrides none.</param>
/// <param name="Creating">Its <c>Creating()</c>, or null.</param>
/// <param name="Updating">Its <c>Updating(changed)</c>, or null.</param>
/// <param name="Deleting">Its <c>Deleting()</c>, or null.</param>
internal sealed record DomainRules(
    Func<object, IAsyncEnumerable<Problem>>? Saving,
    Func<object, IAsyncEnumerable<Problem>>? Creating,
    Func<object, Changes, IAsyncEnumerable<Problem>>? Updating,
    Func<object, IAsyncEnumerable<Problem>>? Deleting);
