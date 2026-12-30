#:property PublishAot=false
// Takes shadcn's published files into the repository: scripts/shadcn/snapshot, with where each came from and its SHA-256.
//   dotnet run scripts/shadcn/fetch.cs -- <commit of shadcn-ui/ui> <tw-animate-css version> <lucide-static version>
// The one step that reaches the network, run by a person (later by the follower). The build and generate.cs read the snapshot only.
// What it brings is data: nothing of it is run.
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args is not [var commit, var animate, var lucide])
{
    Console.Error.WriteLine("usage: dotnet run scripts/shadcn/fetch.cs -- <shadcn commit> <tw-animate-css version> <lucide-static version>");
    return 2;
}

string[] components =
[
    "button", "input", "textarea", "label", "field", "separator", "sheet", "dialog", "alert-dialog", "dropdown-menu", "table",
    "pagination", "empty", "select", "combobox", "input-group", "popover", "calendar", "checkbox", "switch",
];
string[] documented = ["button", "input", "label", "field"];
string[] styles = ["nova", "vega"];

var folder = Path.Combine(Directory.GetCurrentDirectory(), "scripts/shadcn/snapshot");
var icons = File.ReadAllLines(Path.Combine(folder, "../icons.txt")).Where(static line => line.Length > 0 && line[0] != '#').ToArray();
using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("rask-shadcn-snapshot");
var files = new SortedDictionary<string, (string From, byte[] Bytes)>(StringComparer.Ordinal);

var raw = $"https://raw.githubusercontent.com/shadcn-ui/ui/{commit}/";
await Take("shadcn/LICENSE.md", raw + "LICENSE.md");
await Take("shadcn/tailwind.css", raw + "packages/shadcn/src/tailwind.css");
await Take("shadcn/neutral.json", "https://ui.shadcn.com/r/colors/neutral.json");
foreach (var style in styles)
{
    await Take($"shadcn/styles/{style}.css", raw + $"apps/v4/registry/styles/style-{style}.css");
}

foreach (var component in components)
{
    await Take($"shadcn/ui/{component}.tsx", raw + $"apps/v4/registry/bases/base/ui/{component}.tsx");
    foreach (var style in styles)
    {
        // What the site serves to an app: the yardstick generate.cs holds its own reading against.
        await Take($"shadcn/published/{style}/{component}.json", $"https://ui.shadcn.com/r/styles/base-{style}/{component}.json");
    }
}

var tree = JsonNode.Parse(await http.GetStringAsync($"https://api.github.com/repos/shadcn-ui/ui/contents/apps/v4/examples/base?ref={commit}"))!.AsArray()
    .Select(static entry => (string)entry!["name"]!).ToArray();
foreach (var component in documented)
{
    var page = await Take($"shadcn/docs/{component}.mdx", raw + $"apps/v4/content/docs/components/base/{component}.mdx");
    foreach (var example in tree.Where(name => page.Contains($"name=\"{Path.GetFileNameWithoutExtension(name)}\"", StringComparison.Ordinal)))
    {
        await Take($"shadcn/examples/{example}", raw + "apps/v4/examples/base/" + example);
    }
}

await Package("tw-animate-css", animate, static path => path is "LICENSE" or "dist/tw-animate.css");
await Package("lucide-static", lucide, path => path == "LICENSE" || icons.Any(icon => path == $"icons/{icon}.svg"));

if (Directory.Exists(folder))
{
    Directory.Delete(folder, recursive: true);
}

foreach (var (path, (_, bytes)) in files)
{
    var target = Path.Combine(folder, path);
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    File.WriteAllBytes(target, bytes);
}

var manifest = new JsonObject
{
    ["shadcn"] = commit,
    ["tw-animate-css"] = animate,
    ["lucide-static"] = lucide,
    ["files"] = new JsonArray([.. files.Select(static file => new JsonObject
    {
        ["path"] = file.Key, ["from"] = file.Value.From, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(file.Value.Bytes)),
    })]),
};
File.WriteAllText(Path.Combine(folder, "snapshot.json"), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine($"{files.Count} files, {files.Values.Sum(static file => file.Bytes.Length) / 1024} KB");
return 0;

async Task<string> Take(string path, string url)
{
    var bytes = await http.GetByteArrayAsync(url);
    files[path] = (url, bytes);
    return System.Text.Encoding.UTF8.GetString(bytes);
}

// An npm package's files, its tarball held to the integrity the registry gives for that version.
async Task Package(string name, string version, Func<string, bool> wanted)
{
    var about = JsonNode.Parse(await http.GetStringAsync($"https://registry.npmjs.org/{name}/{version}"))!["dist"]!;
    var url = (string)about["tarball"]!;
    var tarball = await http.GetByteArrayAsync(url);
    if ($"sha512-{Convert.ToBase64String(SHA512.HashData(tarball))}" != (string)about["integrity"]!)
    {
        throw new InvalidDataException($"{url} is not what the registry says it is.");
    }

    using var reader = new TarReader(new GZipStream(new MemoryStream(tarball), CompressionMode.Decompress));
    while (reader.GetNextEntry() is { } entry)
    {
        var path = entry.Name[(entry.Name.IndexOf('/') + 1)..];
        if (entry.DataStream is { } data && wanted(path))
        {
            var bytes = new MemoryStream();
            data.CopyTo(bytes);
            files[$"{name}/{path}"] = (url, bytes.ToArray());
        }
    }
}
