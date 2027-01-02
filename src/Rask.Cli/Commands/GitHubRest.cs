using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Rask.Cli.Commands;

/// <summary>
/// The few GitHub REST calls <c>rask ci</c> makes from a workflow: list and delete a repository's old artifacts and caches,
/// and open — or comment on the open — issue of a title. Authenticated with the workflow's token (<c>GH_TOKEN</c> or
/// <c>GITHUB_TOKEN</c>) against <c>GITHUB_API_URL</c>/<c>GITHUB_REPOSITORY</c> (every Actions job has both).
/// </summary>
internal sealed class GitHubRest(HttpClient http, string apiUrl, string repository, string token)
{
    /// <summary>The client for this workflow run, or null when it names no API, repository or token.</summary>
    internal static GitHubRest? FromEnvironment(Func<string, string?> environment, HttpClient http)
    {
        var token = environment("GH_TOKEN") is { Length: > 0 } gh ? gh : environment("GITHUB_TOKEN");
        var repository = environment("GITHUB_REPOSITORY");
        var api = environment("GITHUB_API_URL");
        return string.IsNullOrEmpty(token) || string.IsNullOrEmpty(repository) || string.IsNullOrEmpty(api)
            ? null
            : new GitHubRest(http, api.TrimEnd('/'), repository, token);
    }

    private string Repo => $"{apiUrl}/repos/{repository}";

    /// <summary>Every element of <paramref name="arrayName"/> across the pages of <paramref name="path"/>, read whole first.</summary>
    /// <remarks>Read whole before anything is deleted: deleting while paging would shift the pages under the reader.</remarks>
    public async Task<IReadOnlyList<JsonElement>> ListAsync(string path, string arrayName, CancellationToken cancellationToken)
    {
        var all = new List<JsonElement>();
        for (var page = 1; page < 1000; page++)
        {
            using var response = await SendAsync(HttpMethod.Get, $"{Repo}/{path}?per_page=100&page={page}", null, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (body.ConfigureAwait(false))
            {
                using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken).ConfigureAwait(false);
                var items = document.RootElement.GetProperty(arrayName);
                if (items.GetArrayLength() == 0)
                {
                    break;
                }

                all.AddRange(items.EnumerateArray().Select(static item => item.Clone()));
            }
        }

        return all;
    }

    /// <summary>Deletes <paramref name="path"/> under the repository; whether GitHub took it.</summary>
    public async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"{Repo}/{path}", null, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode;
    }

    /// <summary>Comments on the open issue titled <paramref name="title"/>, or opens it: one issue, however many runs see it.</summary>
    public async Task<string> RaiseIssueAsync(string title, string body, CancellationToken cancellationToken)
    {
        var open = await OpenIssuesAsync(cancellationToken).ConfigureAwait(false);
        var number = open.Where(issue => !issue.TryGetProperty("pull_request", out _)
                && string.Equals(issue.GetProperty("title").GetString(), title, StringComparison.Ordinal))
            .Select(static issue => issue.GetProperty("number").GetInt32())
            .FirstOrDefault();
        if (number > 0)
        {
            using var comment = await SendAsync(HttpMethod.Post, $"{Repo}/issues/{number}/comments", Json(("body", body)), cancellationToken).ConfigureAwait(false);
            comment.EnsureSuccessStatusCode();
            return $"commented on #{number}";
        }

        using var opened = await SendAsync(HttpMethod.Post, $"{Repo}/issues", Json(("title", title), ("body", body)), cancellationToken).ConfigureAwait(false);
        opened.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await opened.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return $"opened #{document.RootElement.GetProperty("number").GetInt32()}";
    }

    // The issues endpoint answers a bare array (one page of 100 is the open issues a repository like this has).
    private async Task<IReadOnlyList<JsonElement>> OpenIssuesAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"{Repo}/issues?state=open&per_page=100", null, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return [.. document.RootElement.EnumerateArray().Select(static item => item.Clone())];
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? json, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("rask-cli", null));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static string Json(params (string Name, string Value)[] fields)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (name, value) in fields)
            {
                writer.WriteString(name, value);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
