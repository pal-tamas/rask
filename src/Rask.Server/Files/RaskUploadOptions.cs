namespace Rask.Server.Files;

/// <summary>
///     Limits on what a client may upload. These are a resource guard, not a validation step: they bound
///     what the server will accept before it reads the body, so a hostile client cannot exhaust disk or
///     memory by uploading forever.
/// </summary>
/// <remarks>
///     Nothing here says a file is <em>safe</em>. Size and count are all that is checked — a file's
///     reported name and content type come from the client and can say anything. Check the contents, and
///     never serve an upload back from a path built out of its supplied name.
/// </remarks>
/// <settings section="Rask:Uploads" page="file-storage" says="the largest file, and how many at once" />
public sealed class RaskUploadOptions
{
    /// <summary>
    ///     The largest single file accepted, in bytes. Default 50 MB. A larger one is rejected with
    ///     <c>413</c> before the body is read.
    /// </summary>
    public long MaxFileSize { get; set; } = 50 * 1024 * 1024;

    /// <summary>How many files one request may carry. Default 16.</summary>
    public int MaxFilesPerRequest { get; set; } = 16;

    /// <summary>
    ///     How many bytes of uploads one session may hold at once; a request over it is answered with <c>413</c>. A file is let go once
    ///     its event has run. <c>0</c> is no limit. Default 256 MB.
    /// </summary>
    public long MaxBytesPerSession { get; set; } = 256 * 1024 * 1024;
}
