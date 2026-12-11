using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>
///     A note's title: filled, at most 120 characters — the rule lives here, so a blank title cannot exist. A blank one is
///     told in the note's own words, so the value says it itself (<c>Required: false</c> hands the blank to its rules).
/// </summary>
public sealed partial record NoteTitle(string Value) : Text(Value, MaxLength: 120, Required: false)
{
    /// <summary>What a blank title is told.</summary>
    public const string Missing = "A note needs a title.";

    /// <inheritdoc />
    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length == 0)
        {
            yield return Problem.Whole(Missing);
        }
    }
}
