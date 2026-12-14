using System.ComponentModel.DataAnnotations;

namespace Rask.Data;

/// <summary>What one entity type is asked before a save writes it: see <see cref="GeneratedDomainRules" />.</summary>
/// <param name="Properties">Each property that carries a validation attribute.</param>
/// <param name="TypeChecks">The validation attributes on the type itself.</param>
/// <param name="Saving">Its <c>Saving()</c>, or null when it overrides none.</param>
/// <param name="Creating">Its <c>Creating()</c>, or null.</param>
/// <param name="Updating">Its <c>Updating(changed)</c>, or null.</param>
/// <param name="Deleting">Its <c>Deleting()</c>, or null.</param>
/// <param name="Words">How a built-in attribute's failure is worded in the reader's language, or null for .NET's own.</param>
internal sealed record DomainRules(
    IReadOnlyList<CheckedProperty> Properties,
    IReadOnlyList<ValidationAttribute> TypeChecks,
    Func<object, IAsyncEnumerable<Problem>>? Saving,
    Func<object, IAsyncEnumerable<Problem>>? Creating,
    Func<object, Changes, IAsyncEnumerable<Problem>>? Updating,
    Func<object, IAsyncEnumerable<Problem>>? Deleting,
    Func<ValidationAttribute, object?, string, string>? Words)
{
    /// <summary>What <paramref name="check" /> failing on <paramref name="value" /> says, having said <paramref name="said" />.</summary>
    internal string Worded(ValidationAttribute check, object? value, string said) => Words?.Invoke(check, value, said) ?? said;
}
