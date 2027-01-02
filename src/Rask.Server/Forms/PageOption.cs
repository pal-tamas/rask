namespace Rask.Server.Forms;

/// <summary>One option of a select.</summary>
internal readonly record struct PageOption(string Value, int At, bool IsSelected, bool IsDisabled);
