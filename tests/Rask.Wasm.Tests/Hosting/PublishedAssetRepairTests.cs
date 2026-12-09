using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Rask.Wasm.Tests.Hosting;

/// <summary>
///     After the prerender rewrote a page, its <c>.br</c>/<c>.gz</c> siblings and the endpoint manifest still describe the
///     boot shell the SDK published — and a host that prefers a precompressed sibling serves the spinner. The repair makes
///     both describe the page again.
/// </summary>
public sealed class PublishedAssetRepairTests : IDisposable
{
    private const string Shell = "<html>the boot shell</html>";
    private const string Page = "<html><body><h1>The prerendered page, much longer than the shell.</h1></body></html>";

    private readonly string _publish = Directory.CreateTempSubdirectory("rask-publish-").FullName;

    private string WwwRoot => Path.Combine(_publish, "wwwroot");

    public void Dispose() => Directory.Delete(_publish, recursive: true);

    [Fact]
    public void A_rewritten_pages_siblings_hold_the_page_and_a_page_without_one_gains_none()
    {
        var index = Published("index.html", Shell, siblings: true);
        var about = Published("about.html", Shell, siblings: false);
        File.WriteAllText(index, Rendered);
        File.WriteAllText(about, Rendered);

        PublishedAssetRepair.RefreshPublishedArtifacts(WwwRoot, [index, about]);

        Assert.Equal(Rendered, Decompress(new BrotliStream(File.OpenRead(index + ".br"), CompressionMode.Decompress)));
        Assert.Equal(Rendered, Decompress(new GZipStream(File.OpenRead(index + ".gz"), CompressionMode.Decompress)));
        Assert.False(File.Exists(about + ".br"));
        Assert.False(File.Exists(about + ".gz"));
    }

    [Fact]
    public void The_manifest_describes_each_variant_by_its_own_bytes_and_the_page_it_decompresses_to()
    {
        var index = Published("index.html", Shell, siblings: true);
        var manifest = Manifest("index.html.br", "index.html");
        File.WriteAllText(index, Rendered);

        PublishedAssetRepair.RefreshPublishedArtifacts(WwwRoot, [index]);

        var endpoints = JsonNode.Parse(File.ReadAllText(manifest))!["Endpoints"]!.AsArray();
        var pageIntegrity = $"sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Rendered)))}";
        var compressed = endpoints.Single(e => (string)e!["AssetFile"]! == "index.html.br")!;
        var plain = endpoints.Single(e => (string)e!["AssetFile"]! == "index.html")!;
        Assert.Equal(new FileInfo(index + ".br").Length.ToString(System.Globalization.CultureInfo.InvariantCulture), Header(compressed, "Content-Length"));
        Assert.Equal(Encoding.UTF8.GetByteCount(Rendered).ToString(System.Globalization.CultureInfo.InvariantCulture), Header(plain, "Content-Length"));
        Assert.Equal(pageIntegrity, Integrity(compressed));
        Assert.Equal(pageIntegrity, Integrity(plain));
    }

    [Fact]
    public void A_manifest_it_cannot_read_is_left_as_it_was()
    {
        var index = Published("index.html", Shell, siblings: true);
        var manifest = Path.Combine(_publish, "App.staticwebassets.endpoints.json");
        File.WriteAllText(manifest, "{ not json");
        File.WriteAllText(index, Rendered);

        PublishedAssetRepair.RefreshPublishedArtifacts(WwwRoot, [index]);

        Assert.Equal("{ not json", File.ReadAllText(manifest));
    }

    private string Published(string name, string content, bool siblings)
    {
        Directory.CreateDirectory(WwwRoot);
        var path = Path.Combine(WwwRoot, name);
        File.WriteAllText(path, content);
        if (siblings)
        {
            File.WriteAllText(path + ".br", "stale brotli of the shell");
            File.WriteAllText(path + ".gz", "stale gzip of the shell");
        }

        return path;
    }

    // Listed compressed-first, the order that once left a variant advertising the shell's integrity.
    private string Manifest(params string[] assets)
    {
        var endpoints = new JsonArray();
        foreach (var asset in assets)
        {
            endpoints.Add(new JsonObject
            {
                ["AssetFile"] = asset,
                ["ResponseHeaders"] = new JsonArray(
                    new JsonObject { ["Name"] = "Content-Length", ["Value"] = "27" },
                    new JsonObject { ["Name"] = "ETag", ["Value"] = "\"shell\"" }),
                ["EndpointProperties"] = new JsonArray(new JsonObject { ["Name"] = "integrity", ["Value"] = "sha256-shell" }),
            });
        }

        var path = Path.Combine(_publish, "App.staticwebassets.endpoints.json");
        File.WriteAllText(path, new JsonObject { ["Endpoints"] = endpoints }.ToJsonString());
        return path;
    }

    private static string Header(JsonNode endpoint, string name) =>
        (string)endpoint["ResponseHeaders"]!.AsArray().Single(h => (string)h!["Name"]! == name)!["Value"]!;

    private static string Integrity(JsonNode endpoint) =>
        (string)endpoint["EndpointProperties"]!.AsArray().Single(p => (string)p!["Name"]! == "integrity")!["Value"]!;

    private static string Decompress(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
