namespace Rask.Pdf;

/// <summary>
///     <c>Pdf.From</c> refused a page that had not finished loading when its time to settle ran out: what it had drawn by
///     then — often its very first render, "Loading…" — is not the page, so it is never printed.
/// </summary>
/// <remarks>
///     <para>
///         The time is the server's for every first render, <c>Rask:Server:QuiescenceTimeout</c> (5 seconds unless
///         set). <see cref="Exception.Message" /> names the page, the time, and what was still out — the component whose
///         <c>OnMount</c> or <c>OnUpdated</c> was still running, or whose <c>Query</c> had nothing yet to show.
///     </para>
///     <para>
///         It is a <see cref="TimeoutException" />, as a print over <c>Rask:Pdf:Timeout</c> is, so code that already
///         catches that keeps working. Thrown from a handler, the reader gets the error toast with its reference, and the
///         message is logged with it.
///     </para>
/// </remarks>
public sealed class PageNotSettledException : TimeoutException
{
    /// <summary>A page was not printed because it had not settled.</summary>
    public PageNotSettledException()
        : this("The page had not settled when its time ran out, so it was not printed.")
    {
    }

    /// <summary>A page was not printed because it had not settled, as <paramref name="message" /> says.</summary>
    /// <param name="message">The page, its time, and what was still out.</param>
    public PageNotSettledException(string message)
        : base(message)
    {
    }

    /// <summary>A page was not printed because it had not settled, as <paramref name="message" /> says.</summary>
    /// <param name="message">The page, its time, and what was still out.</param>
    /// <param name="innerException">What caused it.</param>
    public PageNotSettledException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The page refused: its path, <c>/reports/7</c>, or the component's type name for <c>Pdf.From(component)</c>.</summary>
    public string Page { get; init; } = string.Empty;

    /// <summary>The time it had to settle: <c>Rask:Server:QuiescenceTimeout</c>.</summary>
    public TimeSpan Budget { get; init; }

    /// <summary>What was still out, one line each: <c>ShippingReport (OnMount or OnUpdated)</c>, <c>ShippingRows (a Query read)</c>.</summary>
    public IReadOnlyList<string> Pending { get; init; } = [];
}
