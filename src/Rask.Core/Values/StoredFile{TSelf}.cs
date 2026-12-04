using System.ComponentModel;
using System.Security.Cryptography;
using Rask.Core.Forms;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Values;

/// <summary>
///     The base of a stored file held as a value: one type per field, its rules on the type —
///     <c>[Accepts(".pdf", ".jpg"), MaxSize(Megabytes = 20)] public sealed record InvoiceAttachment : StoredFile&lt;InvoiceAttachment&gt;;</c>
/// </summary>
/// <remarks>
///     <para>
///         <b>Made from a file, checked as it is made.</b> <c>InvoiceAttachment.From(upload)</c> — a form over an operation
///         that takes one makes it from the file picked into its field — and <c>LoadedFile.From("feed.csv", bytes)</c> in code
///         refuse an empty file, one over its <see cref="MaxSizeAttribute" />, one whose extension its
///         <see cref="AcceptsAttribute" /> does not name and one whose bytes are not of that type, with a
///         <see cref="RaskValidationException" /> in the app's language. The form's picker refuses the first three in the
///         browser, before the upload. <c>Rask:Uploads:InvoiceAttachment:MaxSize</c> and <c>:Types</c> override the type's
///         own.
///     </para>
///     <para>
///         <b>Stored with the row that holds it.</b> A value made from a file is pending: its bytes are written through
///         Rask.Storage when the aggregate that holds it is saved, inside that save's transaction, and a save that fails
///         keeps nothing. Five columns, no join — <c>Attachment_Id</c>, <c>_Name</c>, <c>_ContentType</c>, <c>_Size</c>,
///         <c>_Sha256</c> — mapped by convention.
///     </para>
///     <para>
///         <b>Let go with its last holder.</b> A file the save replaces or clears, and the file of a row deleted for good, has
///         its bytes deleted once the save commits — unless another row still holds the same file (one value handed from
///         one aggregate to another is stored once). No manual delete, no orphans.
///     </para>
///     <para>
///         <b>Read back</b> with <see cref="Open" /> (a stream, never the whole file in memory) and handed to a reader with
///         <c>Ui.Download(invoice.Attachment)</c>, which links to a download the owning aggregate's read rights guard
///         (its tenant and its <c>[Authorize]</c>) — never a public URL, unless the type is <see cref="PublicAttribute" />.
///         A <see cref="CompressedAttribute" /> type is kept compressed and read back as it was given.
///     </para>
/// </remarks>
/// <typeparam name="TSelf">The record itself.</typeparam>
#pragma warning disable CA1000 // the field's own type is the DX: InvoiceAttachment.From(upload), as Change<T>.Keep reads
public abstract record StoredFile<TSelf> : IStoredFileValue
    where TSelf : StoredFile<TSelf>, new()
{
    // The bytes still to store; null once stored, and for every value read from a row.
    private Upload? _pending;

    // The form field it was picked in, which a refusal of the store is told under; null for the holder's own path.
    private string? _field;

    /// <summary>The stored file's id; <see cref="Guid.Empty" /> while it is still to be stored.</summary>
    public Guid Id { get; private set; }

    /// <summary>The file's display name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The media type sniffed from its bytes once stored — never the browser's claim.</summary>
    public string ContentType { get; private set; } = "";

    /// <summary>Its size in bytes, as given (before any compression).</summary>
    public long Size { get; private set; }

    /// <summary>
    ///     The SHA-256 of its bytes, lowercase hex — known as soon as it is made, so "this file was loaded before" is a
    ///     query: <c>QueuedFile.Any(q =&gt; q.File.Sha256 == file.Sha256)</c>.
    /// </summary>
    public string Sha256 { get; private set; } = "";

    /// <summary>Whether it is still to be stored — by the save of the aggregate that holds it.</summary>
    public bool IsPending => _pending is not null;

    /// <summary>
    ///     What a form field over this type is told: the extensions it takes, the most it may hold, and what a file is
    ///     told before a byte of it is read. Read by the generated form of an operation that takes one.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static FieldShape Shape => StoredFileRules.Of(typeof(TSelf)).Shape;

    /// <summary>
    ///     A file picked or read into memory, to store with the row that will hold it: <c>InvoiceAttachment.From(upload)</c>.
    /// </summary>
    /// <param name="upload">The file in hand.</param>
    /// <param name="field">The form field it came from, which a refusal is told under; null for the value as a whole.</param>
    /// <returns>The value, pending until the holder is saved.</returns>
    /// <exception cref="RaskValidationException">A rule of the type refuses the file.</exception>
    public static TSelf From(Upload? upload, string? field = null)
    {
        if (StoredFileRules.Of(typeof(TSelf)).Files.Problems(upload) is { Count: > 0 } problems)
        {
            throw new RaskValidationException(
                [.. problems.Select(p => new FieldFailure(p.Message, [Under(field, p.Field)]))]);
        }

        var file = new TSelf();
        file.Hold(upload!, field);
        return file;
    }

    /// <summary>
    ///     A file made in code — a generated report, bytes moved in from an older table: <c>LoadedFile.From("feed.csv", bytes)</c>.
    /// </summary>
    /// <param name="name">Its display name; its extension is checked against the type's <see cref="AcceptsAttribute" />.</param>
    /// <param name="content">Its bytes.</param>
    /// <returns>The value, pending until the holder is saved.</returns>
    /// <exception cref="RaskValidationException">A rule of the type refuses the file.</exception>
    public static TSelf From(string name, byte[] content) => From(Upload.Of(name, content));

    /// <summary>
    ///     Opens its bytes for reading, as they were given — decompressed for a <see cref="CompressedAttribute" /> type —
    ///     streamed from the store rather than read into memory. The caller owns the stream.
    /// </summary>
    /// <param name="cancellationToken">Cancels the open.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="FileNotFoundException">The file is not in the store (or not the current tenant's).</exception>
    public async Task<Stream> Open(CancellationToken cancellationToken = default)
    {
        if (_pending is { } pending)
        {
            return pending.OpenRead();
        }

        var opener = Ambient.Services?.GetService(typeof(IStoredFileOpener)) as IStoredFileOpener
                     ?? throw new InvalidOperationException(
                         $"{typeof(TSelf).Name}.Open() reads through Rask.Storage, which this work does not reach: open it inside a "
                         + "request, an operation or a job of an app with storage.");
        return await opener.Open(Id, cancellationToken).ConfigureAwait(false)
               ?? throw new FileNotFoundException($"Stored file {Id} ({Name}) is not in the store.");
    }

    /// <summary>The file's name.</summary>
    /// <returns>Its display name.</returns>
    public sealed override string ToString() => Name;

    // `Scan` under the field `Attachment` is `Attachment` (a file has no members of its own to point at).
    private static string Under(string? field, string? member) =>
        (field, member) switch
        {
            (null or "", null or "") => "",
            (null or "", _) => member!,
            _ => field!,
        };

    private void Hold(Upload upload, string? field)
    {
        _pending = upload;
        _field = field;
        Name = upload.Name;
        ContentType = "";
        Size = upload.Size;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(upload.Content));
    }

    /// <inheritdoc />
    Upload? IStoredFileValue.Pending => _pending;

    /// <inheritdoc />
    string? IStoredFileValue.Field => _field;

    /// <inheritdoc />
    StoredFileTraits IStoredFileValue.Traits => StoredFileRules.Of(typeof(TSelf)).Traits;

    /// <inheritdoc />
    void IStoredFileValue.Stored(Guid id, string name, string contentType, long size, string sha256) =>
        (Id, Name, ContentType, Size, Sha256, _pending) = (id, name, contentType, size, sha256, null);
}
#pragma warning restore CA1000
