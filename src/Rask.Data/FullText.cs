namespace Rask.Data;

/// <summary>
///     A search box over your own rows, best match first, on SQLite and PostgreSQL. Say which texts of an aggregate are searched, and
///     <c>Post.Search(typed)</c> is a query like any other.
/// </summary>
/// <remarks>
///     <para>
///         What the reader types is words: a row must hold every one, in any order, whatever the case and the accents, and the last may
///         be unfinished. An empty box finds every row. The query goes on with <c>Where</c>, <c>Skip</c> and <c>Take</c>.
///     </para>
///     <para>
///         The index comes with the next migration, filled from the rows that are there, and the database keeps it current.
///         <c>tokenizer: FullTextTokenizer.English</c> finds "running" for "run"; the default is right for any language. SQL Server
///         has no such index here, and the app says so as it starts.
///     </para>
///     <para>
///         <c>FullText.Highlight</c> and <c>FullText.Snippet</c> put <c>MatchStart</c> and <c>MatchEnd</c> around what matched.
///     </para>
///     <para>Draw the marked text piece by piece, so that what a row holds is never taken for markup:</para>
///     <code><![CDATA[
/// public static class Hits
/// {
///     public static IEnumerable<Component> Marked(string text) =>
///         text.Split(FullText.MatchEnd).SelectMany(part => part.Split(FullText.MatchStart) is [var before, var match]
///             ? new Component[] { before, Mark[match] }
///             : [part]);
/// }
///     ]]></code>
///     <para>
///         A context you configure yourself with <c>UseSqlite</c> says <c>UseRaskFullTextSearch()</c> after it. A database made with
///         <c>EnsureCreated</c> has no index.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         An <c>OrderBy</c> after <c>Search</c>: it replaces the order by match. Leave it out, or search with
///         <c>Where(p => p.Title.Contains(typed))</c> when the order matters more than the match.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial class Post : Aggregate<PostId>
/// {
///     public string Title { get; private set; } = "";
///     public string Body { get; private set; } = "";
///     public bool Published { get; private set; }
///
///     public static Task<Post> Create(CreateRequest r) => Create<Post>(r);
///
///     public static void Configure(EntityTypeBuilder<Post> b) => b.HasFullTextSearch(p => new { p.Title, p.Body });
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var typed = "red anv";
/// var hits = await Post.Search(typed)
///     .Where(p => p.Published)
///     .Take(20)
///     .Select(p => new { p.Id, p.Title, Excerpt = FullText.Snippet(p.Body, 12) });
///     ]]></code>
/// </example>
/// <page address="full-text-search" title="Full-text search" group="Data" order="22" description="Name the texts of an aggregate that are searched, and a search is a query like any other: every word, best match first, on SQLite and on PostgreSQL." steps="none" members="FullText" search="Full-text search in EF Core: SQLite and PostgreSQL" />
public static class FullText
{
    /// <summary>Marks the start of a matched term in <see cref="Highlight"/> and <see cref="Snippet"/> output (U+E000, private use).</summary>
    public const char MatchStart = '';

    /// <summary>Marks the end of a matched term in <see cref="Highlight"/> and <see cref="Snippet"/> output (U+E001, private use).</summary>
    public const char MatchEnd = '';

    /// <summary>The whole value of <paramref name="property"/>, with every matched term marked.</summary>
    /// <param name="property">An indexed property of the searched entity, as in <c>p =&gt; FullText.Highlight(p.Title)</c>.</param>
    /// <returns>The marked text, or <see langword="null"/> when the property is <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">Always, when called outside a query — it only has meaning in SQL.</exception>
    public static string? Highlight(string? property) => throw OutsideQuery(nameof(Highlight));

    /// <summary>
    /// The part of <paramref name="property"/> around its best match, at most <paramref name="words"/> words long,
    /// with every matched term marked and <c>…</c> where text was cut.
    /// </summary>
    /// <param name="property">An indexed property of the searched entity, as in <c>p =&gt; FullText.Snippet(p.Body)</c>.</param>
    /// <param name="words">The most words to return, from 1 to 64. Defaults to 12.</param>
    /// <returns>The excerpt, or <see langword="null"/> when the property is <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">Always, when called outside a query — it only has meaning in SQL.</exception>
    public static string? Snippet(string? property, int words = 12) => throw OutsideQuery(nameof(Snippet));

    internal static InvalidOperationException OutsideQuery(string member) => new(
        $"FullText.{member} runs in the database: call it inside Select(...) on a query that calls Search(text), " +
        $"as in Post.Search(text).Select(p => FullText.{member}(p.Title)).");
}
