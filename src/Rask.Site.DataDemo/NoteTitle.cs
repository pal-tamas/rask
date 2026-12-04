using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>A note's title: filled, at most 120 characters — the rule lives here, so a blank title cannot exist.</summary>
public sealed partial record NoteTitle(string Value) : Text(Value, MaxLength: 120);
