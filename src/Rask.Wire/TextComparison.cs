using System.Globalization;

namespace Rask;

/// <summary>How the app compares text, in its own language and every other: case aside, accents kept apart.</summary>
/// <remarks>
///     What SQL Server's <c>_CI_AS</c> collations, PostgreSQL's ICU <c>ks-level2</c> and SQLite's <c>RASK_TEXT</c> say,
///     and what <c>TextOrder</c> orders a list in memory by — one value, so the database and the page cannot drift apart.
/// </remarks>
internal static class TextComparison
{
    /// <summary>What a comparison ignores: case, kana and width — never accents.</summary>
    internal const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreKanaType | CompareOptions.IgnoreWidth;
}
