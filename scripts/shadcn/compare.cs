#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// shadcn's own examples, as recorded from its React components (nova), beside ours, by pixels, in one browser and one font.
//   dotnet run scripts/shadcn/compare.cs -- <folder of recordings> <folder with nova-docs-*.txt> <out dir>
// A yardstick a person runs: the recordings are not in the repository.
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

var (recorded, ours, folder) = (args[0], args[1], Directory.CreateDirectory(args[2]).FullName);
var tailwind = Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/tailwind"), "tailwindcss-*", SearchOption.AllDirectories)
    .Where(static f => !Path.GetFileName(f).StartsWith('.')).Order(StringComparer.Ordinal).Last();
var kit = Path.Combine(Directory.GetCurrentDirectory(), "src/Rask.Ui/Styles");
var pairs = new List<(string Name, string Theirs, string Ours)>();
foreach (var line in Directory.EnumerateFiles(ours, "nova-docs-*.txt").Order(StringComparer.Ordinal).SelectMany(File.ReadAllLines))
{
    var (name, html) = (line.Split('\t')[0], line.Split('\t')[1]);
    var file = Directory.EnumerateFiles(recorded, name + "__*.json").FirstOrDefault();
    if (file is not null && pairs.TrueForAll(p => p.Name != name))
    {
        var state = (string)JsonNode.Parse(File.ReadAllText(file))!["states"]![0]!["html"]!;
        pairs.Add((name, Regex.Match(state, @"data-harness-frame=""""[^>]*>(.*)</div></div>\s*$", RegexOptions.Singleline).Groups[1].Value, html));
    }
}

File.WriteAllText(Path.Combine(folder, "theirs.txt"), System.Net.WebUtility.HtmlDecode(string.Join('\n', pairs.Select(static p => p.Theirs))));
File.WriteAllText(Path.Combine(folder, "ours.txt"), string.Join('\n', pairs.Select(static p => p.Ours)));
var theirSheet = Sheet($"@import \"tailwindcss\" source(none);\n@import \"{kit}/generated/theme.css\";\n@source \"{folder}/theirs.txt\";");
var ourSheet = Sheet($"@import \"tailwindcss\" source(none);\n@import \"{kit}/generated/theme.css\";\n@import \"{kit}/kit.css\";\n@import \"{kit}/parts.css\";\n@import \"{kit}/generated/nova.css\";\n@source \"{folder}/ours.txt\";");

using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var same = 0;
foreach (var (name, theirs, mine) in pairs)
{
    var a = await Shot(theirs, theirSheet, $"{name}-shadcn");
    var b = await Shot(mine, ourSheet, $"{name}-ours");
    var differs = await Differ(a, b);
    same += differs == 0 ? 1 : 0;
    Console.WriteLine($"{name}: {(differs == 0 ? "the same" : differs + " pixels of 640000 differ")}");
}

Console.WriteLine($"{same} of {pairs.Count} the same to the pixel");

string Sheet(string css)
{
    var (input, output) = (Path.Combine(folder, "in.css"), Path.Combine(folder, "out.css"));
    File.WriteAllText(input, css);
    using var process = Process.Start(new ProcessStartInfo(tailwind, ["-i", input, "-o", output]) { RedirectStandardError = true, WorkingDirectory = folder })!;
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? File.ReadAllText(output) : throw new InvalidOperationException(error);
}

async Task<byte[]> Shot(string html, string css, string name)
{
    var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 640 }, ReducedMotion = ReducedMotion.Reduce });
    await page.SetContentAsync($"<html><head><style>{css}</style><style>*,*::before,*::after{{transition:none!important;animation:none!important}}</style></head><body><div style='padding:48px;display:flex;justify-content:center;align-items:flex-start'>{html}</div></body></html>");
    var shot = await page.ScreenshotAsync(new() { Path = $"{folder}/{name}.png" });
    await page.CloseAsync();
    return shot;
}

async Task<int> Differ(byte[] a, byte[] b)
{
    var page = await browser.NewPageAsync();
    var count = await page.EvaluateAsync<int>("""
        async ([a, b]) => { const read = async s => { const i = new Image(); i.src = 'data:image/png;base64,' + s; await i.decode(); const c = new OffscreenCanvas(i.width, i.height).getContext('2d'); c.drawImage(i, 0, 0); return c.getImageData(0, 0, i.width, i.height).data; };
          const [x, y] = [await read(a), await read(b)]; let n = 0; for (let i = 0; i < x.length; i += 4) if (x[i] !== y[i] || x[i + 1] !== y[i + 1] || x[i + 2] !== y[i + 2]) n++; return n; }
        """, new[] { Convert.ToBase64String(a), Convert.ToBase64String(b) });
    await page.CloseAsync();
    return count;
}
