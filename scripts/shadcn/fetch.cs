#:property PublishAot=false
// Takes shadcn's published files into the repository: scripts/shadcn/snapshot, with where each came from and its SHA-256.
//   dotnet run scripts/shadcn/fetch.cs                      the newest: main of shadcn-ui/ui, and the packages' latest releases
//   dotnet run scripts/shadcn/fetch.cs -- <commit of shadcn-ui/ui> <tw-animate-css version> <lucide-static version>
// The one step that reaches the network, and follow.cs runs it. The build and generate.cs read the snapshot only.
// What it brings is data: nothing of it is run. Where no file moved the snapshot stays as it is, whatever number the newest has.
// Exit 75 when nothing can be known now: an upstream that did not answer, or a commit shadcn's own site may not be built from yet.
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

const int Unanswered = 75;
if (args.Length is not (0 or 3))
{
    Console.Error.WriteLine("usage: dotnet run scripts/shadcn/fetch.cs [-- <shadcn commit> <tw-animate-css version> <lucide-static version>]");
    return 2;
}

using var http = Environment.GetEnvironmentVariable("RASK_UPSTREAM_FIXTURES") is { Length: > 0 } answers ? new HttpClient(new Saved(answers)) : new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("rask-shadcn-snapshot");
try
{
    return await Fetch();
}
catch (InvalidOperationException moved)
{
    Console.Error.WriteLine(moved.Message);
    return 1;
}
catch (Exception silent) when (silent is HttpRequestException or TaskCanceledException)
{
    Console.Error.WriteLine("shadcn did not answer: " + silent.Message);
    return Unanswered;
}

async Task<int> Fetch()
{
    string[] styles = ["nova", "vega"];

    var folder = Path.Combine(Directory.GetCurrentDirectory(), "scripts/shadcn/snapshot");
    var files = new SortedDictionary<string, (string From, byte[] Bytes)>(StringComparer.Ordinal);

    var (commit, animate, lucide) = args is [var one, var two, var three] ? (one, two, three) : ("", await Latest("tw-animate-css"), await Latest("lucide-static"));
    if (commit.Length == 0)
    {
        var head = JsonNode.Parse(await Api("commits/main"))!;
        commit = (string)head["sha"]!;
        if (DateTimeOffset.Parse((string)head["commit"]!["committer"]!["date"]!, System.Globalization.CultureInfo.InvariantCulture) > DateTimeOffset.UtcNow.AddHours(-1))
        {
            Console.Error.WriteLine($"{commit} is less than an hour old: what shadcn's site serves may still be the commit's before it.");
            return Unanswered;
        }
    }

    var raw = $"https://raw.githubusercontent.com/shadcn-ui/ui/{commit}/";
    await Take("shadcn/LICENSE.md", raw + "LICENSE.md");
    await Take("shadcn/tailwind.css", raw + "packages/shadcn/src/tailwind.css");
    await Take("shadcn/neutral.json", "https://ui.shadcn.com/r/colors/neutral.json");
    foreach (var style in styles)
    {
        await Take($"shadcn/styles/{style}.css", raw + $"apps/v4/registry/styles/style-{style}.css");
    }

    // Every component of the Base UI set. Sonner is the one shadcn's own Toast replaced.
    foreach (var component in (await Listed("registry/bases/base/ui")).Where(static name => name.EndsWith(".tsx", StringComparison.Ordinal) && name[0] != '_' && name != "sonner.tsx").Select(static name => name[..^4]))
    {
        await Take($"shadcn/ui/{component}.tsx", raw + $"apps/v4/registry/bases/base/ui/{component}.tsx");
        foreach (var style in styles)
        {
            // What the site serves to an app: the yardstick generate.cs holds its own reading against.
            await Take($"shadcn/published/{style}/{component}.json", $"https://ui.shadcn.com/r/styles/base-{style}/{component}.json");
        }
    }

    // Their pages, and the examples a page shows. The right-to-left copies are left out.
    var tree = (await Listed("examples/base")).ToHashSet(StringComparer.Ordinal);
    foreach (var document in (await Listed("content/docs/components/base")).Where(static name => name.EndsWith(".mdx", StringComparison.Ordinal)))
    {
        var page = await Take($"shadcn/docs/{document}", raw + $"apps/v4/content/docs/components/base/{document}");
        foreach (var example in Regex.Matches(page, @"<ComponentPreview\b[^>]*?\bname=""([\w-]+)""").Select(static m => m.Groups[1].Value).Distinct().Where(static name => !name.EndsWith("-rtl", StringComparison.Ordinal)))
        {
            if (!tree.Contains(example + ".tsx"))
            {
                Console.WriteLine($"{document} shows {example}, which is not among the examples.");
                continue;
            }

            await Take($"shadcn/examples/{example}.tsx", raw + $"apps/v4/examples/base/{example}.tsx");
        }
    }

    // What the theme's variables are, and how a page goes dark.
    await Take("shadcn/docs/theming.mdx", raw + "apps/v4/content/docs/(root)/theming.mdx");
    await Take("shadcn/docs/dark-mode.mdx", raw + "apps/v4/content/docs/dark-mode/index.mdx");
    await Take("shadcn/docs/dark-mode-vite.mdx", raw + "apps/v4/content/docs/dark-mode/vite.mdx");

    // What shadcn wrote for a component's behaviour, in its own package @shadcn/react: the browser's half is made from it (behaviour.cs).
    foreach (var package in new[] { "message-scroller", "questionnaire" })
    {
        foreach (var file in (await In($"packages/react/src/{package}")).Where(static name => name != "index.ts" && !name.Contains(".test.", StringComparison.Ordinal) && !name.EndsWith(".md", StringComparison.Ordinal)))
        {
            await Take($"shadcn/react/{package}/{file}", raw + $"packages/react/src/{package}/{file}");
        }
    }

    // Which recharts shadcn's charts are drawn with: the engine of Rask.Core is held to that one (charts.cs).
    var recharts = (string)JsonNode.Parse(await http.GetStringAsync(raw + "apps/v4/package.json"))!["dependencies"]!["recharts"]!;

    // And those charts, which its site shows on pages of their own.
    foreach (var chart in (await Listed("registry/new-york-v4/charts")).Where(static name => name.StartsWith("chart-", StringComparison.Ordinal) && name.EndsWith(".tsx", StringComparison.Ordinal)))
    {
        await Take($"shadcn/charts/{chart}", raw + $"apps/v4/registry/new-york-v4/charts/{chart}");
    }

    // Which of them stand on one page, and in which order.
    await Take("shadcn/charts/pages/charts.tsx", raw + "apps/v4/app/(app)/charts/charts.tsx");

    // The cards of its front page, and the page that lays them out (cards/index.tsx).
    foreach (var card in (await In("apps/v4/app/(app)/(root)/cards")).Where(static name => name.EndsWith(".tsx", StringComparison.Ordinal)))
    {
        await Take($"shadcn/cards/{card}", raw + $"apps/v4/app/(app)/(root)/cards/{card}");
    }

    // Its blocks: a page and the components beside it, and what each is called. Its previews are pages of its own site.
    var blocks = JsonNode.Parse(await Take("shadcn/blocks/blocks.json", raw + "apps/v4/registry/__blocks__.json"))!.AsArray().Select(static block => (string)block!["name"]!).Where(static name => !name.StartsWith("preview", StringComparison.Ordinal)).ToList();
    foreach (var block in blocks)
    {
        const string Base = "apps/v4/registry/bases/base/blocks/";
        foreach (var file in await In(Base + block))
        {
            await Take($"shadcn/blocks/{block}/{file}", raw + $"{Base}{block}/{file}");
        }

        foreach (var file in await In($"{Base}{block}/components"))
        {
            await Take($"shadcn/blocks/{block}/components/{file}", raw + $"{Base}{block}/components/{file}");
        }
    }

    await Take("shadcn/react/use-render/index.ts", raw + "packages/react/src/use-render/index.ts");

    // The data table's own parts, which its page shows from the Tasks example.
    foreach (var part in new[] { "column-header", "pagination", "view-options" })
    {
        await Take($"shadcn/data-table/data-table-{part}.tsx", raw + $"apps/v4/app/(app)/examples/tasks/components/data-table-{part}.tsx");
    }

    await Package("tw-animate-css", animate, static (path, _) => path is "LICENSE" or "dist/tw-animate.css");
    // All of Lucide, in one file: a line an icon, its name and what its <svg> holds.
    var drawings = new SortedDictionary<string, string>(StringComparer.Ordinal);
    await Package("lucide-static", lucide, (path, bytes) =>
    {
        if (path.StartsWith("icons/", StringComparison.Ordinal) && path.EndsWith(".svg", StringComparison.Ordinal))
        {
            drawings[path[6..^4]] = Paths(System.Text.Encoding.UTF8.GetString(bytes));
        }

        return path == "LICENSE";
    });
    files["lucide-static/icons.txt"] = (files["lucide-static/LICENSE"].From, System.Text.Encoding.UTF8.GetBytes(string.Concat(drawings.Select(static icon => $"{icon.Key} {icon.Value}\n"))));

    // The same files under a newer number: nothing moved.
    var kept = Path.Combine(folder, "snapshot.json");
    if (args.Length == 0 && File.Exists(kept) && JsonNode.Parse(File.ReadAllText(kept)) is { } before && (string?)before["recharts"] == recharts
        && before["files"]!.AsArray().Select(static f => ((string)f!["path"]!, (string)f["sha256"]!)).SequenceEqual(files.Select(static f => (f.Key, Convert.ToHexStringLower(SHA256.HashData(f.Value.Bytes))))))
    {
        Console.WriteLine($"Nothing moved: {files.Count} files as they were.");
        return 0;
    }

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
        ["recharts"] = recharts,
        ["files"] = new JsonArray([.. files.Select(static file => new JsonObject
        {
            ["path"] = file.Key, ["from"] = file.Value.From, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(file.Value.Bytes)),
        })]),
    };
    File.WriteAllText(Path.Combine(folder, "snapshot.json"), manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    Console.WriteLine($"{files.Count} files, {files.Values.Sum(static file => file.Bytes.Length) / 1024} KB");
    return 0;

    Task<string[]> Listed(string path) => In("apps/v4/" + path);

    async Task<string> Latest(string package) => (string)JsonNode.Parse(await http.GetStringAsync($"https://registry.npmjs.org/{package}/latest"))!["version"]!;

    async Task<string[]> In(string path) => [.. JsonNode.Parse(await Api($"contents/{path}?ref={commit}"))!.AsArray()
        .Where(static entry => (string)entry!["type"]! == "file").Select(static entry => (string)entry!["name"]!)];

    // GitHub answers an anonymous caller sixty times an hour, one with a token more.
    async Task<string> Api(string path)
    {
        using var asks = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/shadcn-ui/ui/" + path);
        if (Environment.GetEnvironmentVariable("GH_TOKEN") is { Length: > 0 } token)
        {
            asks.Headers.Authorization = new("Bearer", token);
        }

        using var said = await http.SendAsync(asks);
        said.EnsureSuccessStatusCode();
        return await said.Content.ReadAsStringAsync();
    }

    static string Paths(string svg) => Regex.Replace(svg[(svg.IndexOf('>', svg.IndexOf("<svg", StringComparison.Ordinal)) + 1)..svg.LastIndexOf("</svg>", StringComparison.Ordinal)], @"\s*\n\s*", "").Replace(" />", "/>", StringComparison.Ordinal);

    async Task<string> Take(string path, string url)
    {
        using var answer = await http.GetAsync(url);
        if (answer.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"STOP shadcn has no {url} any more: teach fetch.cs where {path} is now."); // it did answer
        }

        answer.EnsureSuccessStatusCode();
        var bytes = await answer.Content.ReadAsByteArrayAsync();
        files[path] = (url, bytes);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    // An npm package's files, its tarball held to the integrity the registry gives for that version: each handed over by its path; the ones kept as they are say so.
    async Task Package(string name, string version, Func<string, byte[], bool> kept)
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
            if (entry.DataStream is not { } data)
            {
                continue;
            }

            var bytes = new MemoryStream();
            data.CopyTo(bytes);
            if (kept(path, bytes.ToArray()))
            {
                files[$"{name}/{path}"] = (url, bytes.ToArray());
            }
        }
    }
}

// Saved answers in place of the network, one file for each URL, named as every follower names them (scripts/upstream/upstream.py, fixture_name).
internal sealed class Saved(string folder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var file = Path.Combine(folder, Regex.Replace(request.RequestUri!.OriginalString.Split("://")[1], "[^A-Za-z0-9.-]+", "_"));
        return File.Exists(file) ? Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(File.ReadAllBytes(file)) }) : throw new HttpRequestException($"no saved answer for {request.RequestUri}");
    }
}
