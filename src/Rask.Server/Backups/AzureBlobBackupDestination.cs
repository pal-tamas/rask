using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

namespace Rask.Backups;

/// <summary>
/// Backups kept as block blobs in an Azure Blob Storage container, over its REST API — no SDK. The box writes with a SAS
/// that may only CREATE (<c>sp=c</c>): every write says <c>If-None-Match: *</c>, so even a credential that could would
/// never write over a backup, and one that cannot change or delete is refused nothing it needs. Listing and reading back
/// take the read SAS, given at restore time only.
/// </summary>
/// <remarks>
/// <para>
///     A backup up to <see cref="SingleShotLimit"/> goes in one Put Blob; a bigger one in blocks of <see cref="BlockSize"/>
///     committed by one Put Block List, which is what makes it appear — a backup cut off half-way never wears its name.
///     Retention is the storage account's lifecycle rule (delete after 30 days): a create-only credential cannot delete,
///     which is the point of it.
/// </para>
/// </remarks>
internal sealed class AzureBlobBackupDestination(AzureBlobAddress address, string? writeSas, string? readSas, HttpClient http)
    : IBackupDestination
{
    /// <summary>The newest REST version the operations used here have had since 2019; pinned so an answer never changes shape.</summary>
    private const string Version = "2023-11-03";

    internal const long SingleShotLimit = 256L * 1024 * 1024;

    internal const int BlockSize = 16 * 1024 * 1024;

    public string Describe => address.Describe;

    public bool Prunes => false;

    public async Task Add(string path, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var sas = writeSas ?? throw new InvalidOperationException(
            "No SAS to write backups with: set Rask:Backups:Sas (a SAS of the container with create permission only).");
        if (content.CanSeek && content.Length - content.Position <= SingleShotLimit)
        {
            await PutBlob(path, content, sas, cancellationToken).ConfigureAwait(false);
            return;
        }

        await PutBlocks(path, content, sas, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<string>> List(string prefix, CancellationToken cancellationToken)
    {
        var sas = ReadSas();
        var found = new List<string>();
        string? marker = null;
        do
        {
            var query = $"restype=container&comp=list&prefix={Uri.EscapeDataString(address.Prefix + prefix)}"
                        + (marker is null ? "" : "&marker=" + Uri.EscapeDataString(marker));
            using var request = Request(HttpMethod.Get, address.ContainerUri(query, sas));
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            await Ensure(response, "list the backups in", cancellationToken).ConfigureAwait(false);
            var xml = XDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            found.AddRange(xml.Descendants("Blob")
                .Select(static blob => blob.Element("Name")?.Value)
                .OfType<string>()
                .Where(name => name.StartsWith(address.Prefix, StringComparison.Ordinal))
                .Select(name => name[address.Prefix.Length..]));
            marker = xml.Root?.Element("NextMarker")?.Value;
        }
        while (!string.IsNullOrEmpty(marker));

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    public async Task Download(string path, Stream into, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, address.BlobUri(path, null, ReadSas()));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await Ensure(response, $"read {path} from", cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            await body.CopyToAsync(into, cancellationToken).ConfigureAwait(false);
        }
    }

    public Task<int> Prune(string prefix, DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

    private async Task PutBlob(string path, Stream content, string sas, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Put, address.BlobUri(path, null, sas));
        request.Headers.Add("x-ms-blob-type", "BlockBlob");
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        request.Content = new StreamContent(content);
        request.Content.Headers.ContentLength = content.Length - content.Position;
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            await Ensure(response, $"add {path} to", cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PutBlocks(string path, Stream content, string sas, CancellationToken cancellationToken)
    {
        var ids = new List<string>();
        var buffer = ArrayPool<byte>.Shared.Rent(BlockSize);
        try
        {
            int read;
            while ((read = await content.ReadAtLeastAsync(buffer.AsMemory(0, BlockSize), BlockSize, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false)) > 0)
            {
                // Every id of one blob must be as long as the others: a fixed-width counter, base64'd.
                var id = Convert.ToBase64String(Encoding.ASCII.GetBytes(ids.Count.ToString("D8", CultureInfo.InvariantCulture)));
                using var request = Request(HttpMethod.Put, address.BlobUri(path, $"comp=block&blockid={Uri.EscapeDataString(id)}", sas));
                request.Content = new ByteArrayContent(buffer, 0, read);
                using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
                await Ensure(response, $"add a block of {path} to", cancellationToken).ConfigureAwait(false);
                ids.Add(id);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        var list = new XElement("BlockList", ids.Select(static id => new XElement("Latest", id)));
        using var commit = Request(HttpMethod.Put, address.BlobUri(path, "comp=blocklist", sas));
        commit.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        commit.Content = new StringContent(list.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/xml");
        using var committed = await http.SendAsync(commit, cancellationToken).ConfigureAwait(false);
        if (committed.StatusCode != HttpStatusCode.Conflict)
        {
            await Ensure(committed, $"commit {path} to", cancellationToken).ConfigureAwait(false);
        }
    }

    private string ReadSas() => readSas ?? throw new InvalidOperationException(
        "Reading backups back needs the read SAS, which the box never holds: give it for this command as Rask__Backups__ReadSas "
        + "(rask db … --remote passes RASK_BACKUP_READ_SAS from your environment).");

    private static HttpRequestMessage Request(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("x-ms-version", Version);
        return request;
    }

    // The answer's status and Azure's error code — never the URI, which carries the SAS.
    private async Task Ensure(HttpResponseMessage response, string doing, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var code = response.Headers.TryGetValues("x-ms-error-code", out var codes) ? codes.FirstOrDefault() : null;
        var hint = response.StatusCode == HttpStatusCode.Forbidden
            ? " The SAS does not allow it, or it has expired."
            : "";
        _ = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        throw new HttpRequestException(
            $"Could not {doing} {address.Describe}: HTTP {(int)response.StatusCode}{(code is null ? "" : " " + code)}.{hint}",
            inner: null,
            response.StatusCode);
    }
}
