namespace Rask.Server.Forms;

/// <summary>What a form of a first page carries, sealed, so that a post of it can be taken by a host that never saw the page.</summary>
/// <param name="Once">Random: a submit that began under it is not begun again.</param>
/// <param name="Address">The path and query the page was drawn at: the field of one page is nothing on another.</param>
/// <param name="Place">What tells the form from every other, with the words around it, the same on every host (<see cref="PageForms" />).</param>
/// <param name="Look">The same without the words: where what was typed is put back when they have changed.</param>
/// <param name="Tenant">The tenant the page was drawn in; null where there is none.</param>
/// <param name="Shown">A digest of every row and version the page showed; 0 when it showed none.</param>
/// <param name="Rows">
///     Those rows one by one, on a page that answers a post: from then on only the form's own and the ones its handler writes count, or a list that changes every
///     few seconds would refuse every press for good. Null on a first page.
/// </param>
internal sealed record FormStamp(Guid Once, string Address, UInt128 Place, UInt128 Look, string? Tenant, ulong Shown, IReadOnlyDictionary<ulong, int>? Rows = null)
{
    /// <summary>The most rows one holds; a page that shows more is judged by the digest.</summary>
    internal const int MostRows = 512;
}
