namespace Rask.Site.Frame;

/// <summary>One statement of a file and what it does in the app.</summary>
internal sealed record Lesson(string Key, string Starts, int Lines, string Says)
{
    /// <summary>Where the statement stands on the page, for a link to it.</summary>
    public string Id => IdOf(Key);

    internal static string IdOf(string key) => "code-" + key;
}
