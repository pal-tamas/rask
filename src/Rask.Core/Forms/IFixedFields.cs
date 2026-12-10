namespace Rask.Core.Forms;

/// <summary>
///     A form model whose fields may be fixed one instance at a time: a row of an aggregate's list written through its
///     verbs, whose members the change verb does not take are fixed once the row is saved, and all of whose members are
///     fixed while the row is marked removed.
/// </summary>
/// <remarks>
///     A control bound to a fixed field is drawn read-only (a text or number input) or disabled, as one the work in
///     flight may not write (<see cref="RaskValidation.RegisterReadOnlyFields" />) is: nothing is written at the call
///     site. The generated row model of a list written through its verbs implements it.
/// </remarks>
public interface IFixedFields
{
    /// <summary>Whether the field of this name is fixed on this instance now. Asked on every render.</summary>
    /// <param name="member">The field's name: the model's property.</param>
    /// <returns>True when the field is shown but not changed.</returns>
    bool IsFixed(string member);
}
