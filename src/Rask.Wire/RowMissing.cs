namespace Rask;

/// <summary>Rask's own <see cref="NotFound" />: a key no row has, a query that matched nothing.</summary>
#pragma warning disable RCS1194 // a refusal is built from its sentence and failures, never from a bare message
internal sealed class RowMissing : NotFound
#pragma warning restore RCS1194
{
    private readonly string _sentence;

    internal RowMissing(string sentence, Exception? innerException = null)
        : base(null, innerException) =>
        _sentence = sentence;

    /// <summary>The name of what was looked for — the aggregate's type name — when Rask threw it.</summary>
    internal string? Subject { get; init; }

    /// <summary>The key that was looked for, or null when a query matched nothing.</summary>
    internal object? Key { get; init; }

    /// <summary>
    ///     Whether a page's write found its row gone, and the page has read it again: the sentence is said to the reader
    ///     (a deletion meanwhile), where a row missing elsewhere says nothing on a page.
    /// </summary>
    internal bool Reread { get; init; }

    /// <summary>What the log says, the key with it, where the sentence is a reader's and names none; null for the sentence.</summary>
    internal string? Logged { get; init; }

    public override string Sentence => _sentence;

    /// <summary>For the log: <see cref="Logged" />, else the sentence.</summary>
    public override string Message => Logged ?? _sentence;
}
