namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Collapsible</c>: a button that shows and hides a part of the page. The two may stand anywhere inside it.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Opening is the browser's, with no round trip. <c>Bind</c> or <c>OnOpenChange</c> hears whether it is open; with
///         neither, the page isn't told.
///     </para>
///     <para><b>Controlled State</b></para>
///     <para>Bound, the member is written as the reader opens and shuts it, and opens or shuts it when the page writes it.</para>
/// </remarks>
public sealed partial class UiCollapsible : UiDisclosure;
