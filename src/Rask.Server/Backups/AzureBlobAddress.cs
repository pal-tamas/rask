using System.Net;

namespace Rask.Backups;

/// <summary>
/// An Azure Blob container, and the folder in it backups go under, from the one URL <c>Rask:Backups:Destination</c> holds:
/// <c>https://account.blob.core.windows.net/container/optional/folder</c>. An emulator on this machine (Azurite) names
/// the account in the path instead — <c>http://127.0.0.1:10000/devstoreaccount1/container</c> — and is the only place
/// plain HTTP is taken: a SAS sent over it anywhere else would be readable on the way.
/// </summary>
internal sealed record AzureBlobAddress(Uri Container, string Prefix)
{
    /// <summary>The container and folder, for messages: the URL without any query.</summary>
    public string Describe => Container.GetLeftPart(UriPartial.Path) + (Prefix.Length == 0 ? "" : "/" + Prefix.TrimEnd('/'));

    /// <summary>The container's URL with <paramref name="query"/> and the SAS.</summary>
    public Uri ContainerUri(string query, string sas) => new($"{Container.GetLeftPart(UriPartial.Path)}?{query}&{Clean(sas)}");

    /// <summary>A blob's URL: the folder, then <paramref name="path"/>, each segment escaped; <paramref name="query"/> before the SAS.</summary>
    public Uri BlobUri(string path, string? query, string sas)
    {
        var escaped = string.Join('/', (Prefix + path).Split('/').Select(Uri.EscapeDataString));
        return new Uri($"{Container.GetLeftPart(UriPartial.Path)}/{escaped}?{(query is null ? "" : query + "&")}{Clean(sas)}");
    }

    /// <summary>The address <paramref name="destination"/> names, or null with <paramref name="why"/> when it names none.</summary>
    public static AzureBlobAddress? Parse(string destination, out string? why)
    {
        why = null;
        if (!Uri.TryCreate(destination, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            why = $"'{destination}' is not an http(s) URL.";
            return null;
        }

        var local = uri.IsLoopback || IPAddress.TryParse(uri.Host, out _);
        if (string.Equals(uri.Scheme, "http", StringComparison.Ordinal) && !uri.IsLoopback)
        {
            why = "An Azure Blob destination is https: the SAS would cross the network readable over plain http.";
            return null;
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            why = "Put the SAS in Rask:Backups:Sas, not in the destination URL: the URL is said in logs and messages.";
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var containerAt = local ? 2 : 1;
        if (segments.Length < containerAt)
        {
            why = $"'{destination}' names no container: https://<account>.blob.core.windows.net/<container>[/<folder>].";
            return null;
        }

        var container = new Uri($"{uri.Scheme}://{uri.Authority}/{string.Join('/', segments[..containerAt])}");
        var folder = segments.Length > containerAt ? string.Join('/', segments[containerAt..]) + "/" : "";
        return new AzureBlobAddress(container, folder);
    }

    private static string Clean(string sas) => sas.TrimStart('?');
}
