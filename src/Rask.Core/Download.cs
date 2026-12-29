using Rask.Core.Routing;

namespace Rask.Core;

/// <summary>
///     Data from another server and files in and out of the browser: an <c>HttpClient</c>, a file input and one call to hand over a file.
///     A page is written the same way on the server and in WebAssembly.
/// </summary>
/// <remarks>
///     <para><b>Reading from another server</b></para>
///     <para>
///         Register the <c>HttpClient</c> once, take it in the constructor and read in <c>OnMount</c>. Hand it the component's
///         <c>CancellationToken</c>, and leaving the page ends the request.
///     </para>
///     <code source="DataHttpRegister.cs">The registration: https://rask.sh/docs/guides/http-and-files/</code>
///     <code source="DataHttpFetch.cs">A page that reads: https://rask.sh/docs/guides/http-and-files/</code>
///     <para><b>A file from the reader</b></para>
///     <para>
///         <c>OnFiles</c> of a file input gives the handler what was picked: name, size, type and <c>OpenReadStream</c>. To keep one,
///         <see href="https://rask.sh/docs/guides/file-storage/">save it</see> in that handler.
///     </para>
///     <code source="DataUpload.cs">Pick a file: https://rask.sh/docs/guides/http-and-files/</code>
///     <para><b>A file to the reader</b></para>
///     <para>
///         <c>Download.File</c> in a handler, and the browser saves it. The link behind it works once, for this user alone. For a large
///         file pass a stream; for one at an address of its own write an endpoint.
///     </para>
///     <code source="DataDownload.cs">Download a file: https://rask.sh/docs/guides/http-and-files/</code>
///     <para><b>The common mistake</b></para>
///     <para>Keeping the picked file in a field for a later button. It can be read only until its handler returns.</para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Export : Component
/// {
///     protected override Component? Render() => Button.OnClick(Save)["Export"];
///
///     private static void Save() => Download.File("orders.csv", "id;total\n1;4500\n"u8.ToArray(), "text/csv");
/// }
///     ]]></code>
/// </example>
/// <page address="http-and-files" title="HTTP &amp; files" group="Backend services" order="11" steps="none" members="Download" search="HttpClient, uploads and downloads in C# pages" />
public static class Download
{
    /// <summary>Hands the browser <paramref name="bytes" /> to save as <paramref name="filename" />.</summary>
    /// <param name="filename">The name the browser's save dialog suggests.</param>
    /// <param name="bytes">The file.</param>
    /// <param name="contentType">Its MIME type; <c>application/octet-stream</c> when left out.</param>
    /// <exception cref="InvalidOperationException">Called outside an event handler.</exception>
    public static void File(string filename, byte[] bytes, string? contentType = null) =>
        Navigator.RequireCurrent().Download(filename, bytes, contentType);

    /// <summary>
    ///     Hands the browser <paramref name="stream" /> to save as <paramref name="filename" />; the host reads it and
    ///     disposes of it. The one for a large file.
    /// </summary>
    /// <param name="filename">The name the browser's save dialog suggests.</param>
    /// <param name="stream">The file, readable.</param>
    /// <param name="contentType">Its MIME type; <c>application/octet-stream</c> when left out.</param>
    /// <exception cref="InvalidOperationException">Called outside an event handler.</exception>
    public static void File(string filename, Stream stream, string? contentType = null) =>
        Navigator.RequireCurrent().Download(filename, stream, contentType);
}
