namespace Rask.Data;

/// <summary>Text in the order of the app's language, inside a query — which a bare <c>OrderBy</c> is now.</summary>
public static class TextOrderExtensions
{
    /// <summary>The id of the warning a call to <see cref="InTextOrder" /> raises, whose quick-fix takes it out.</summary>
    internal const string ObsoleteId = "RASK200";

    /// <summary>
    ///     Obsolete: the text itself, in the order of the app's language — which every text column is ordered in already,
    ///     so <c>OrderBy(d =&gt; d.Name.InTextOrder())</c> is <c>OrderBy(d =&gt; d.Name)</c>.
    /// </summary>
    /// <param name="text">A text column.</param>
    /// <returns><paramref name="text" />, unchanged.</returns>
    /// <remarks>
    ///     <para>
    ///         The app's language decides how its database orders and compares text: every text column of SQLite and
    ///         PostgreSQL is created in it, and on SQL Server <c>UseRaskSqlServer</c> writes its collation into each text
    ///         <c>ORDER BY</c>. RASK200 says so at each call, and its quick-fix (Fix all included) takes the calls out.
    ///     </para>
    ///     <para>
    ///         Until then it still orders as it did: <c>[Name] COLLATE Hungarian_100_CI_AS_SC</c> on SQL Server,
    ///         <c>COLLATE "RASK_TEXT"</c> on SQLite, <c>COLLATE rask_text</c> on PostgreSQL.
    ///     </para>
    /// </remarks>
#pragma warning disable S1133 // Deprecated on purpose: RASK200's quick-fix takes the apps' calls out, and it goes at 1.0.
    [Obsolete(
        "A bare OrderBy(x => x.Name) is in the app's language's order on every database: take InTextOrder() out (its quick-fix does).",
        DiagnosticId = ObsoleteId,
        UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask200")]
    public static string InTextOrder(this string text) => text;
#pragma warning restore S1133
}
