using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>What one checklist item says: filled, at most 200 characters.</summary>
public sealed partial record NoteItemText(string Value) : Text(Value, MaxLength: 200);
