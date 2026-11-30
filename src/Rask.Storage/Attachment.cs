using Rask.Values;

namespace Rask.Storage;

/// <summary>
///     A stored file an aggregate holds as a value — <c>public Attachment? Document { get; private set; }</c> — saved
///     with the row that holds it, and removed with it.
/// </summary>
/// <remarks>
///     <para>
///         <b>The row and the file are one write.</b> An operation takes the file as a file value object and keeps it with
///         <see cref="Of(FileValue, string)" /> — <c>public void Attach(InvoiceScan scan) =&gt; Scan = Attachment.Of(scan);</c> —
///         or as <see cref="Of(Saving, string)" /> —
///         <c>vehicle.Attach(Attachment.Of(Files.Save(upload.OpenReadStream, upload.Name, upload.Size)))</c> — and nothing is
///         stored yet: the bytes are written when the aggregate is saved, inside the operation's transaction. A save that
///         fails or rolls back leaves no file behind; a file the store refuses (too large, a type not allowed) is a
///         <c>RaskValidationException</c> on the property, as any other rule is.
///     </para>
///     <para>
///         <b>A file replaced or cleared is deleted once the save commits</b>, and so is the file of a row deleted for
///         good (a soft-deleted row keeps it). Never before: a save that fails still has its file.
///     </para>
///     <para>
///         It is a value object of four columns — <c>Document_Id</c>, <c>Document_Name</c>, <c>Document_ContentType</c>,
///         <c>Document_Size</c> — so the row says what the file is without a join. Serve it through
///         <c>Files.Download(document.Id)</c> or <c>Files.Share(document.Id)</c>, behind the page's own authorization.
///         It may be held anywhere in the row: on the aggregate, on a child row, inside a value object, in a list or a
///         JSON column — each is stored and let go the same way.
///     </para>
/// </remarks>
public sealed record Attachment
{
    // The upload still to store; null once it is stored, and for every attachment read from a row.
    private Saving? _pending;

    private Attachment(Guid id, string name, string contentType, long size)
    {
        Id = id;
        Name = name;
        ContentType = contentType;
        Size = size;
    }

    private Attachment(Saving pending, string name, string? field)
        : this(Guid.Empty, name, "", 0)
    {
        _pending = pending;
        Field = field;
    }

    /// <summary>The stored file's id: what <c>Files.Download</c>, <c>Files.Share</c> and <c>Files.OpenRead</c> take.</summary>
    public Guid Id { get; private set; }

    /// <summary>The file's display name, reduced to a safe leaf.</summary>
    public string Name { get; private set; }

    /// <summary>The media type sniffed from its bytes (or stated with <c>.As(…)</c>), never the browser's claim.</summary>
    public string ContentType { get; private set; }

    /// <summary>Its size in bytes.</summary>
    public long Size { get; private set; }

    /// <summary>Whether it is still to be stored — by the save of the aggregate that holds it.</summary>
    public bool IsPending => _pending is not null;

    // The form field it was picked in, which a refusal of the store is told under; null for the property's own path.
    internal string? Field { get; }

    /// <summary>
    ///     A file to store with the row: <c>Attachment.Of(Files.Save(upload.OpenReadStream, upload.Name, upload.Size))</c>, or
    ///     <c>Attachment.Of(Files.Save(xml, "bevallas.xml").As("application/xml"))</c>. Nothing is written until the
    ///     aggregate that holds it is saved.
    /// </summary>
    /// <remarks>
    ///     A form over an operation that takes an <see cref="Attachment" /> hands the file the reader picked on as
    ///     <c>Attachment.Of(Files.Save(picked.OpenRead(), picked.Name), "Field")</c>, so a file the store refuses is told
    ///     under that field.
    /// </remarks>
    /// <param name="saving">The save, still being worded — <c>.Public()</c> and <c>.As(…)</c> are kept.</param>
    /// <param name="field">The form field the file was picked in, or null for the property that holds it.</param>
    /// <returns>The attachment, pending until that save.</returns>
    public static Attachment Of(Saving saving, string? field = null) => new(saving, saving.Name, field);

    /// <summary>
    ///     The file a file value object holds, to store with the row: <c>Scan = Attachment.Of(scan)</c> in the operation that
    ///     takes an <c>InvoiceScan scan</c>. Its rules were asked as it was made; nothing is written until the aggregate that
    ///     holds it is saved, and the store sniffs its type and checks its size again then.
    /// </summary>
    /// <param name="file">The file value object.</param>
    /// <param name="field">The form field the file was picked in, or null for the property that holds it.</param>
    /// <returns>The attachment, pending until that save.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file" /> is null.</exception>
    public static Attachment Of(FileValue file, string? field = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Of(Files.Save(file.File.OpenRead(), file.File.Name), field);
    }

    /// <summary>A file already stored — the <see cref="StoredFile" /> a <c>Files.Save</c> returned.</summary>
    /// <param name="file">The stored file.</param>
    /// <returns>The attachment naming it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file" /> is null.</exception>
    public static Attachment Of(StoredFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new(file.Id, file.Name, file.ContentType, file.Size);
    }

    /// <summary>
    ///     Stores the pending file, once, and names it from then on — in place, so the attachment is stored wherever it is
    ///     held: on the row, inside a value object, in a list.
    /// </summary>
    internal async Task<StoredFile> Store(CancellationToken cancellationToken)
    {
        var file = await _pending!.Value.In(cancellationToken).AsTask().ConfigureAwait(false);
        (Id, Name, ContentType, Size, _pending) = (file.Id, file.Name, file.ContentType, file.Size, null);
        return file;
    }
}
