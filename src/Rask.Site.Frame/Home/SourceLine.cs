namespace Rask.Site.Frame;

/// <summary>A line of a file: its text in stretches of one colour (<c>k</c> keyword, <c>s</c> string, <c>t</c> type …, <c>_</c> none), and the lesson it belongs to.</summary>
internal sealed record SourceLine(int Number, IReadOnlyList<(char Kind, string Text)> Words, Lesson? Lesson);
