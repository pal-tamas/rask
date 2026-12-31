namespace Rask.Site.Frame;

/// <summary>A line of a file: its words with the kind of each, and the lesson it belongs to.</summary>
internal sealed record SourceLine(int Number, IReadOnlyList<(string Kind, string Text)> Words, Lesson? Lesson);
