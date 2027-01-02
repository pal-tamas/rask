using System.Net;
using System.Text;
using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>
/// The box writes backups to Azure Blob with a create-only SAS: every write asks to CREATE (<c>If-None-Match: *</c>), an
/// answer that the blob is already there is a backup sent before, and nothing ever reads, lists or deletes without the
/// read SAS a restore brings.
/// </summary>
public sealed class AzureBlobBackupDestinationTests
{
    private const string WriteSas = "sv=2023-11-03&sp=c&sig=write";

    private const string ReadSas = "?sv=2023-11-03&sp=rl&sig=read";

    private static AzureBlobAddress Address() =>
        AzureBlobAddress.Parse("https://acct.blob.core.windows.net/backups/tracker", out _)!;

    [Fact]
    public async Task A_backup_is_created_in_one_put_that_refuses_to_write_over_anything()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Created));
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, null, new HttpClient(handler));

        await destination.Add("tracker/2026/12/tracker_full_20261203T023000Z.bak.gz", new MemoryStream([1, 2, 3]), CancellationToken.None);

        var put = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, put.Method);
        Assert.Equal("https://acct.blob.core.windows.net/backups/tracker/tracker/2026/12/tracker_full_20261203T023000Z.bak.gz?sv=2023-11-03&sp=c&sig=write", put.Uri);
        Assert.Equal("*", put.Headers["If-None-Match"]);
        Assert.Equal("BlockBlob", put.Headers["x-ms-blob-type"]);
        Assert.Equal(3, put.Body.Length);
    }

    [Fact]
    public async Task A_blob_already_there_counts_as_sent()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Conflict));
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, null, new HttpClient(handler));

        var added = await Record.ExceptionAsync(() => destination.Add("tracker/x.bak", new MemoryStream([1]), CancellationToken.None));

        Assert.Null(added);
    }

    [Fact]
    public async Task A_refusal_says_the_status_and_azures_code_but_never_the_sas()
    {
        var handler = new RecordingHandler(_ =>
        {
            var refused = new HttpResponseMessage(HttpStatusCode.Forbidden);
            refused.Headers.Add("x-ms-error-code", "AuthorizationPermissionMismatch");
            return refused;
        });
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, null, new HttpClient(handler));

        var failed = await Assert.ThrowsAsync<HttpRequestException>(() => destination.Add("tracker/x.bak", new MemoryStream([1]), CancellationToken.None));

        Assert.Contains("HTTP 403 AuthorizationPermissionMismatch", failed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("sig=", failed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Listing_without_the_read_sas_is_refused_before_anything_is_asked()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, null, new HttpClient(handler));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => destination.List("tracker/", CancellationToken.None));

        Assert.Contains("RASK_BACKUP_READ_SAS", refused.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_listing_follows_every_page_and_answers_paths_under_the_folder()
    {
        var pages = new Queue<string>([
            "<EnumerationResults><Blobs><Blob><Name>tracker/tracker/2026/12/b.bak</Name></Blob></Blobs><NextMarker>m2</NextMarker></EnumerationResults>",
            "<EnumerationResults><Blobs><Blob><Name>tracker/tracker/2026/12/a.trn</Name></Blob></Blobs><NextMarker/></EnumerationResults>",
        ]);
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(pages.Dequeue()) });
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, ReadSas, new HttpClient(handler));

        var listed = await destination.List("tracker/", CancellationToken.None);

        Assert.Equal(["tracker/2026/12/a.trn", "tracker/2026/12/b.bak"], listed);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("prefix=tracker%2Ftracker%2F", handler.Requests[0].Uri, StringComparison.Ordinal);
        Assert.Contains("marker=m2", handler.Requests[1].Uri, StringComparison.Ordinal);
        Assert.EndsWith("&sv=2023-11-03&sp=rl&sig=read", handler.Requests[1].Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pruning_is_the_storage_lifecycles_a_create_only_sas_deletes_nothing()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, ReadSas, new HttpClient(handler));

        var pruned = await destination.Prune("tracker/", DateTimeOffset.MaxValue, CancellationToken.None);

        Assert.Equal(0, pruned);
        Assert.False(destination.Prunes);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_backup_too_big_for_one_put_goes_in_blocks_committed_by_a_create_only_list()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Created));
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, null, new HttpClient(handler));
        var unseekable = new UnseekableStream(new byte[AzureBlobBackupDestination.BlockSize + 10]);

        await destination.Add("tracker/big.bak", unseekable, CancellationToken.None);

        Assert.Equal(3, handler.Requests.Count);
        Assert.Contains("comp=block&blockid=", handler.Requests[0].Uri, StringComparison.Ordinal);
        Assert.Equal(10, handler.Requests[1].Body.Length);
        Assert.Contains("comp=blocklist", handler.Requests[2].Uri, StringComparison.Ordinal);
        Assert.Equal("*", handler.Requests[2].Headers["If-None-Match"]);
        Assert.Contains("<Latest>MDAwMDAwMDA=</Latest><Latest>MDAwMDAwMDE=</Latest>", Encoding.UTF8.GetString(handler.Requests[2].Body), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_download_reads_the_blob_with_the_read_sas()
    {
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([7, 8, 9]) });
        var destination = new AzureBlobBackupDestination(Address(), WriteSas, ReadSas, new HttpClient(handler));
        using var into = new MemoryStream();

        await destination.Download("tracker/2026/12/tracker_full_20261203T023000Z.bak.gz", into, TestContext.Current.CancellationToken);

        Assert.Equal([7, 8, 9], into.ToArray());
        Assert.Equal("https://acct.blob.core.windows.net/backups/tracker/tracker/2026/12/tracker_full_20261203T023000Z.bak.gz?sv=2023-11-03&sp=rl&sig=read", handler.Requests[0].Uri);
        Assert.Equal("https://acct.blob.core.windows.net/backups/tracker", destination.Describe);
    }

    [Fact]
    public async Task Writing_without_the_write_sas_says_which_key_to_set()
    {
        var destination = new AzureBlobBackupDestination(Address(), null, ReadSas, new HttpClient(new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Created))));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => destination.Add("tracker/x.bak", new MemoryStream([1]), TestContext.Current.CancellationToken));

        Assert.Contains("Rask:Backups:Sas", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://acct.blob.core.windows.net/backups", "https://acct.blob.core.windows.net/backups", "")]
    [InlineData("https://acct.blob.core.windows.net/backups/tracker/prod", "https://acct.blob.core.windows.net/backups", "tracker/prod/")]
    [InlineData("http://127.0.0.1:10000/devstoreaccount1/backups", "http://127.0.0.1:10000/devstoreaccount1/backups", "")]
    public void An_address_splits_into_the_container_and_the_folder(string destination, string container, string prefix)
    {
        var address = AzureBlobAddress.Parse(destination, out var why);

        Assert.Null(why);
        Assert.Equal(container, address!.Container.ToString().TrimEnd('/'));
        Assert.Equal(prefix, address.Prefix);
    }

    [Theory]
    [InlineData("http://acct.blob.core.windows.net/backups", "https")]
    [InlineData("https://acct.blob.core.windows.net/backups?sv=1&sig=x", "Rask:Backups:Sas")]
    [InlineData("https://acct.blob.core.windows.net/", "names no container")]
    [InlineData("ftp://acct/backups", "not an http(s) URL")]
    public void An_address_that_would_leak_the_sas_or_names_no_container_is_refused(string destination, string said)
    {
        var address = AzureBlobAddress.Parse(destination, out var why);

        Assert.Null(address);
        Assert.Contains(said, why, StringComparison.Ordinal);
    }

    private sealed record Seen(HttpMethod Method, string Uri, Dictionary<string, string> Headers, byte[] Body);

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(static h => h.Key, static h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Requests.Add(new Seen(request.Method, request.RequestUri!.AbsoluteUri, headers, body));
            return answer(request);
        }
    }

    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
