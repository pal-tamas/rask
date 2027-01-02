namespace Rask.Server.Forms;

/// <summary>What a form of a first page carries, sealed, so that a post of it can be taken by a host that never saw the page.</summary>
/// <param name="Once">Random: a submit that began under it is not begun again.</param>
/// <param name="Address">The path and query the page was drawn at: the field of one page is nothing on another.</param>
/// <param name="Place">Where the form stands in its page, the same on every host.</param>
/// <param name="Tenant">The tenant the page was drawn in; null where there is none.</param>
/// <param name="Shown">A digest of every row and version the page showed; 0 when it showed none.</param>
internal sealed record FormStamp(Guid Once, string Address, UInt128 Place, string? Tenant, ulong Shown);
