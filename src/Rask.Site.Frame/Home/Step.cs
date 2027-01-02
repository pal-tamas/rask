namespace Rask.Site.Frame;

/// <summary>One step of what happens: the statement that does it, and what it does.</summary>
internal sealed record Step(string Key, string Says)
{
    /// <summary>The file the statement stands in.</summary>
    public string File { get; } = SourceFile.Aggregate.Lessons.Any(lesson => string.Equals(lesson.Key, Key, StringComparison.Ordinal)) ? SourceFile.Aggregate.Name : SourceFile.Page.Name;
}
