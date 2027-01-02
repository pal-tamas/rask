namespace Rask.Server.Forms;

/// <summary>A sentence a page says at its top to the post it answers.</summary>
/// <param name="Text">The sentence, in the reader's language.</param>
/// <param name="IsError">Something went wrong: drawn in red, and read out at once.</param>
internal readonly record struct PageSentence(string Text, bool IsError);
