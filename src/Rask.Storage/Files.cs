using System.ComponentModel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Storage;

/// <summary>
///     Files the app keeps: an upload, a report, a scan. They live in the app's own database until you name a disk, an S3 bucket or Azure,
///     and an aggregate can hold one as a property.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>What it does</description></listheader>
///         <item><term><c>Files.Save(file.OpenReadStream, file.Name, file.Size)</c></term><description>keeps an upload, inside its handler</description></item>
///         <item><term><c>Files.Save(stream, "report.pdf")</c></term><description>keeps what the app made</description></item>
///         <item><term><c>.Public()</c>, then <c>Files.Url(id)</c></term><description>an address anybody may open</description></item>
///         <item><term><c>Files.Share(id)</c></term><description>an address that ends by itself</description></item>
///         <item><term><c>Files.Download(id)</c></term><description>the answer of an endpoint of yours, after your own check</description></item>
///         <item><term><c>Files.OpenRead(id)</c>, <c>Files.Delete(id)</c></term><description>its bytes, and its end</description></item>
///     </list>
///     <para><b>A file of a row</b></para>
///     <para>
///         Declare what is accepted as a <c>FileValue</c>, take it in a method and hold an <c>Attachment</c>, as below. A form over the
///         method shows a field for the file, the file is saved with the row, and goes when the row lets go of it.
///     </para>
///     <para>
///         The type of a file is read from its bytes, not from what the browser says. A user finds the files of their own tenant alone.
///         <c>Rask:Storage</c> in <c>appsettings.json</c> has the largest size and the types allowed.
///     </para>
///     <para><b>What a browser is sent</b></para>
///     <para>
///         Raster images, sound and video open in the browser; anything else is a download, and HTML, SVG and XML never open on your
///         origin. The name a file came with is only shown, never part of where it is kept. What your own code made may say what it is:
///         <c>Files.Save(xml, "return.xml").As("application/xml")</c>.
///     </para>
///     <para>
///         A file too large or of a type not allowed is a <c>FileRejectedException</c> and nothing is kept. Its <c>Reason</c> says
///         which, for the sentence you show. An allowed <c>image/*</c> does not let SVG in: that one is named, <c>image/svg+xml</c>.
///     </para>
///     <para>
///         Where the bytes go, and what a backup holds, is <see cref="StorageOptions">where files are kept</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Keeping the picked file for later. It can be read only until its handler returns: save it there and keep the id.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record PlateNumber(string Value) : Text(Value, MaxLength: 20);
/// public sealed partial record Scan(Upload File) : FileValue(File, MaxSize: 10.Megabytes, Types: [".pdf", ".jpg"]);
///
/// public sealed partial class Vehicle : Aggregate<VehicleId>
/// {
///     public PlateNumber Plate { get; private set; }
///     public Attachment? Papers { get; private set; }
///
///     public static Task<Vehicle> Create(CreateRequest r) => Create<Vehicle>(r);
///
///     public void Attach(Scan scan) => Papers = Attachment.Of(scan);
/// }
///
/// public sealed partial class PhotoPicker : Component
/// {
///     private string? _photo;
///
///     protected override Component? Render() =>
///     [
///         Input.Of<string>().Type(InputType.File).OnFiles(Keep),
///         _photo is null ? null : Img.Src(_photo).Alt("The photo you chose")
///     ];
///
///     private async Task Keep(IReadOnlyList<IRaskFile> picked)
///     {
///         if (picked is [var file, ..])
///         {
///             var saved = await Files.Save(file.OpenReadStream, file.Name, file.Size).Public();
///             _photo = Files.Url(saved.Id);
///         }
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="file-storage" title="Files" group="Backend services" order="6" description="Keep an upload in one line, hold a file on an aggregate, and hand it back by an address that ends or after your own check. Kept in the database, on disk or S3." steps="none" members="Files" search="File uploads and storage in .NET: database, S3, Azure" />
public static class Files
{
    /// <summary>
    ///     Stores an upload and records it. Pass the opener as a method group — <c>file.OpenReadStream</c> —
    ///     and Rask calls it once, with the storage limit.
    /// </summary>
    /// <param name="openRead">Opens the content, given the largest size to accept.</param>
    /// <param name="name">The display name, as the user's file was called.</param>
    /// <param name="size">The declared size in bytes, checked before anything is read.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public static Saving Save(
        Func<long, CancellationToken, Stream> openRead, string name, long size, CancellationToken cancellationToken = default) =>
        new(null, openRead ?? throw new ArgumentNullException(nameof(openRead)), null, name, size, cancellationToken);

    /// <summary>Stores <paramref name="content" /> under the display name <paramref name="name" />.</summary>
    /// <param name="content">The bytes to store. Read to the end, not disposed.</param>
    /// <param name="name">The display name.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    public static Saving Save(Stream content, string name, CancellationToken cancellationToken = default) =>
        new(null, null, content ?? throw new ArgumentNullException(nameof(content)), name, 0, cancellationToken);

    /// <summary>The row for <paramref name="id" />, or <c>null</c> when there is none.</summary>
    public static Task<StoredFile?> Get(Guid id, CancellationToken cancellationToken = default) =>
        Resolve().Get(id, Ambient.Or(cancellationToken));

    /// <summary>Opens the file's bytes, or <c>null</c> when there is no such file. The caller owns the stream.</summary>
    public static Task<Stream?> OpenRead(Guid id, CancellationToken cancellationToken = default) =>
        Resolve().OpenRead(id, Ambient.Or(cancellationToken));

    /// <summary>Removes the file. <c>false</c> when there was no such file.</summary>
    public static Task<bool> Delete(Guid id, CancellationToken cancellationToken = default) =>
        Resolve().Delete(id, Ambient.Or(cancellationToken));

    /// <summary>The public URL of a file saved with <c>.Public()</c>. Reads nothing, so it is free in a render.</summary>
    public static string Url(Guid id) => Resolve().Url(id);

    /// <summary>A link to any file that stops working after the <c>For</c> step: <c>Share(id).For(15.Minutes)</c>. It cannot be taken back sooner.</summary>
    public static Sharing Share(Guid id, CancellationToken cancellationToken = default) =>
        new(null, id, cancellationToken);

    /// <summary>A response that streams the file, for an endpoint that has checked the caller may see it.</summary>
    public static IResult Download(Guid id) => Resolve().Download(id);

    /// <summary>
    ///     Whether Rask.Storage is registered at all. For an operator surface that renders "off" rather than
    ///     failing — <c>Rask.Dashboard</c> does exactly that. An app should not branch on this: a call with
    ///     nothing registered throws and names the registration that fixes it.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static bool IsOn =>
        Faked.Value is not null || Ambient.Services?.GetService<IFiles>() is not null;

    /// <summary>What <c>Files.Fake()</c> put in the way of the real store, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<IFiles?> Faked = new();

    internal static IFiles Resolve()
    {
        if (Faked.Value is { } fake)
        {
            return fake;
        }

        return Ambient.Reach<IFiles>("Files", "Program.cs says c.Data.Off()", "AddRaskStorage<AppDbContext>()");
    }
}
