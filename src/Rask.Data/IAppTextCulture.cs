namespace Rask.Data;

/// <summary>
///     Marks the options extension of a Rask provider (<c>UseRaskSqlite</c>, <c>UseRaskPostgres</c>,
///     <c>UseRaskSqlServer</c>) that carries the app's language to its model: <see cref="TextOrderConventionSetPlugin" />
///     reads it, so every text column is ordered and compared in it.
/// </summary>
/// <remarks>
///     The language is a part of the extension's service-provider identity, so two contexts of one type configured in
///     two languages — two hosts in one test process — build two models, never share one.
/// </remarks>
internal interface IAppTextCulture
{
    /// <summary>The app's language, as a BCP&#160;47 tag.</summary>
    string TextCulture { get; }
}
