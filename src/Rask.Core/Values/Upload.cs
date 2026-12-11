using Rask.Core.Forms;

namespace Rask.Values;

/// <summary>
///     A file in hand, read into memory as it was picked — so it is still there when the form is submitted, long after
///     the browser's own handle has gone. What a file value object holds
///     (<c>record InvoiceScan(Upload File) : FileValue(File, …)</c>), what a form holds in a file field, and what
///     <c>Ui.Field.Bind</c> draws.
/// </summary>
/// <remarks>
///     Its name, size and media type are the browser's word. A <see cref="FileValue" /> checks the size, the extension
///     and the bytes' own signature as it is made, and the store sniffs the type again when the file is saved.
/// </remarks>
public sealed class Upload
{
    /// <summary>The most a picked file is read up to when nothing else is said: the store's own default limit, 50 MB.</summary>
    public const long DefaultMaxSize = 50 * 1024 * 1024;

    private readonly byte[] _content;

    private Upload(string name, string contentType, byte[] content)
    {
        Name = name;
        ContentType = contentType;
        _content = content;
    }

    /// <summary>The file's name as the reader's machine called it.</summary>
    public string Name { get; }

    /// <summary>The media type the browser claimed.</summary>
    public string ContentType { get; }

    /// <summary>How many bytes were read.</summary>
    public long Size => _content.LongLength;

    // The bytes, for the signature a FileValue checks: no copy, no I/O.
    internal ReadOnlySpan<byte> Content => _content;

    /// <summary>Reads <paramref name="file" /> into memory while its handle is still open.</summary>
    /// <param name="file">The file the browser handed over.</param>
    /// <param name="maxSize">The most bytes to read; a larger file is refused.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file in hand.</returns>
    /// <exception cref="IOException">The file is larger than <paramref name="maxSize" />.</exception>
    public static async Task<Upload> Read(IRaskFile file, long maxSize = DefaultMaxSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Size > maxSize)
        {
            throw new IOException($"'{file.Name}' is {file.Size} bytes, more than the {maxSize} a file may be.");
        }

        using var buffer = new MemoryStream();
        var source = file.OpenReadStream(maxSize, cancellationToken);
        await using (source.ConfigureAwait(false))
        {
            await source.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        return new Upload(file.Name, file.ContentType, buffer.ToArray());
    }

    /// <summary>A file made in code — a test's, a loader's, or one the page built itself.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="content">Its bytes.</param>
    /// <param name="contentType">Its media type, as a browser would claim it.</param>
    /// <returns>The file in hand.</returns>
    public static Upload Of(string name, byte[] content, string contentType = "application/octet-stream")
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(content);
        return new Upload(name, contentType, [.. content]);
    }

    /// <summary>Opens what was read, from the start.</summary>
    /// <returns>A read-only stream over the bytes.</returns>
    public Stream OpenRead() => new MemoryStream(_content, writable: false);

    /// <summary>The name, as a list of files shows it.</summary>
    /// <returns>The file's name.</returns>
    public override string ToString() => Name;
}
