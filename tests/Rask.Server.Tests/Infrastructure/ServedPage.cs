namespace Rask.Server.Tests.Infrastructure;

/// <summary>A page as a browser without script has it: what it was served, and the forms in it as HTML sends them.</summary>
internal sealed record ServedPage(string Html, string CacheControl)
{
    public ServedForm this[string id] => ServedForm.In(Html, id);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<ServedPage> ReadAsync(HttpResponseMessage answer) =>
        new(await answer.Content.ReadAsStringAsync(Token), answer.Headers.CacheControl?.ToString() ?? "");

    public static async Task<ServedPage> OpenAsync(RaskTestHost host, string path, string? reader = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept", "text/html");
        if (reader is not null)
        {
            request.Headers.Add("reader", reader);
        }

        using var answer = await host.Http.SendAsync(request, Token);
        return await ReadAsync(answer);
    }

    public static async Task<HttpResponseMessage> SendAsync(
        RaskTestHost host, string path, ServedForm form, string? reader = null, string? origin = "http://localhost", string? site = "same-origin", bool chunked = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(form.Posts()) };
        request.Headers.Add("Accept", "text/html");
        request.Headers.TransferEncodingChunked = chunked;
        foreach (var (name, value) in new[] { ("Origin", origin), ("Sec-Fetch-Site", site), ("reader", reader) })
        {
            if (value is not null)
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }

        return await host.Http.SendAsync(request, Token);
    }
}
