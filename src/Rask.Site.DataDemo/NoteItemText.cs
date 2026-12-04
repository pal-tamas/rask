using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>
///     What one checklist item says: filled, at most 200 characters. A blank one is told in the checklist's own words
///     (<c>Required: false</c> hands the blank to its rules).
/// </summary>
public sealed partial record NoteItemText(string Value) : Text(Value, MaxLength: 200, Required: false)
{
    /// <summary>What a blank item is told.</summary>
    public const string Missing = "An item says something.";

    /// <inheritdoc />
    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length == 0)
        {
            yield return Problem.Whole(Missing);
        }
    }
}
