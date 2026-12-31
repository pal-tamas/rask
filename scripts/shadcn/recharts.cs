#:package Microsoft.Playwright@1.66.0
#:property PublishAot=false
// Asks recharts itself: draws every chart of shadcn's registry with it, in a browser, and keeps its <svg> in scripts/shadcn/recharts. charts.cs holds
// the engine of Rask.Core to these, and ChartsAsRechartsTests every example of the documentation.
//   dotnet run scripts/shadcn/recharts.cs            with the version the snapshot names
// It reaches the network: recharts, React and what they stand on, from npm, each held to the integrity the registry gives, into a folder of its own
// under the system's temporary files. They run in the browser's sandbox only. esbuild is the one Rask's build has fetched (~/.rask/typescript).
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

const string Answers = "scripts/shadcn/recharts";
const string Charts = "scripts/shadcn/snapshot/shadcn/charts";
var version = (string)JsonNode.Parse(File.ReadAllText("scripts/shadcn/snapshot/snapshot.json"))!["recharts"]!;
var work = Directory.CreateTempSubdirectory("recharts-").FullName;
using var http = new HttpClient();
var there = new HashSet<string>(StringComparer.Ordinal);

// ---- What it runs on ---------------------------------------------------------------------------------------------------------------

await Package("recharts", version);
foreach (var name in new[] { "react", "react-dom", "react-is" })
{
    await Package(name, "19.2.0");
}

foreach (var (name, at) in new[] { ("clsx", "2.1.1"), ("tailwind-merge", "3.3.1"), ("lucide-react", "0.544.0") })
{
    await Package(name, at);
}

// The newest version of a range `^1.2.3`, `2.x.x`, `8.x.x || 9.x.x`: of the last alternative's major, and that is all these packages ask.
async Task Package(string name, string range)
{
    if (!there.Add(name))
    {
        return;
    }

    var all = JsonNode.Parse(await http.GetStringAsync($"https://registry.npmjs.org/{name}"))!["versions"]!.AsObject();
    var wanted = range.Split("||")[^1].Trim();
    var exact = all.ContainsKey(wanted) ? wanted : null;
    var bare = Regex.Match(wanted, @"\d+(?:\.\d+)*").Value.Split('.');
    var prefix = bare[0] == "0" && bare.Length > 1 ? $"0.{bare[1]}." : bare[0].Length == 0 ? "" : bare[0] + ".";
    var chosen = exact ?? all.Select(static v => v.Key).Where(v => !v.Contains('-') && v.StartsWith(prefix, StringComparison.Ordinal)).MaxBy(static v => Version.Parse(v))
        ?? throw new InvalidDataException($"npm has no {name} {range}");
    var about = all[chosen]!;
    var tarball = await http.GetByteArrayAsync((string)about["dist"]!["tarball"]!);
    if ($"sha512-{Convert.ToBase64String(SHA512.HashData(tarball))}" != (string)about["dist"]!["integrity"]!)
    {
        throw new InvalidDataException($"{name} {chosen} is not what the registry says it is.");
    }

    var folder = Path.GetFullPath(Path.Combine(work, "node_modules", name));
    using var reader = new TarReader(new GZipStream(new MemoryStream(tarball), CompressionMode.Decompress));
    while (reader.GetNextEntry() is { } entry)
    {
        var path = Path.GetFullPath(Path.Combine(folder, entry.Name[(entry.Name.IndexOf('/') + 1)..]));
        if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile && path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
        }
    }

    foreach (var (needs, of) in about["dependencies"]?.AsObject() ?? [])
    {
        await Package(needs, (string)of!);
    }
}

// ---- The charts, in one bundle -----------------------------------------------------------------------------------------------------

Directory.CreateDirectory(Path.Combine(work, "src"));
void Write(string file, string text) => File.WriteAllText(Path.Combine(work, "src", file), text);
Write("cn.ts", "import {clsx} from 'clsx'; import {twMerge} from 'tailwind-merge'; export const cn = (...a) => twMerge(clsx(a));");
Write("chart.tsx", File.ReadAllText("scripts/shadcn/snapshot/shadcn/ui/chart.tsx").Replace("from \"cn\"", "from \"./cn\"", StringComparison.Ordinal));
// What stands around a chart is not asked about: plain boxes.
Write("around.tsx", "const D = () => ({children}: any) => <div>{children}</div>;\n" + string.Concat(new[] { "Card", "CardContent", "CardDescription", "CardFooter", "CardHeader", "CardTitle", "CardAction", "Select", "SelectContent", "SelectItem", "SelectTrigger", "SelectValue" }.Select(static n => $"export const {n} = D();\n")));
string[] charts = [.. Directory.EnumerateFiles(Charts, "*.tsx").Select(static f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal)];
var main = "import {createRoot} from 'react-dom/client'; import {createElement} from 'react';\n";
for (var i = 0; i < charts.Length; i++)
{
    var source = File.ReadAllText($"{Charts}/{charts[i]}.tsx");
    source = Regex.Replace(source, @"""@/[^""]*/ui/chart""", "\"./chart\"");
    source = Regex.Replace(source, @"""@/[^""]*/ui/\w+""", "\"./around\"");
    Write(charts[i] + ".tsx", source);
    main += $"import * as C{i} from './{charts[i]}';\n";
}

Write("main.tsx", main + $"const all: any = {{{string.Join(", ", charts.Select(static (c, i) => $"'{c}': C{i}"))}}};\n(window as any).show = (n: string) => createRoot(document.getElementById('root')!).render(createElement(Object.values(all[n]).find(f => typeof f === 'function') as any));\n");
var esbuild = Directory.EnumerateFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/typescript/esbuild"), "esbuild*", SearchOption.AllDirectories).Where(static f => Path.GetFileName(f) is "esbuild" or "esbuild.exe").Order(StringComparer.Ordinal).Last();
using (var bundled = Process.Start(new ProcessStartInfo(esbuild, ["src/main.tsx", "--bundle", "--jsx=automatic", "--format=iife", "--log-level=error", "--define:process.env.NODE_ENV=\"production\"", "--outfile=out.js"]) { WorkingDirectory = work })!)
{
    await bundled.WaitForExitAsync();
    if (bundled.ExitCode != 0)
    {
        return 1;
    }
}

// ---- What it draws -----------------------------------------------------------------------------------------------------------------

var letters = Convert.ToBase64String(File.ReadAllBytes("src/Rask.Old/Fonts/inter-latin.woff2"));
using var playwright = await Playwright.CreateAsync();
await using var browser = await playwright.Chromium.LaunchAsync();
var failed = 0;
// The box shadcn draws a chart for before it is measured (initialDimension), and a legend of one line: what Rask draws first, too.
foreach (var chart in charts)
{
    // Less motion: recharts then draws at once what it would else grow into.
    var page = await browser.NewPageAsync(new() { ReducedMotion = ReducedMotion.Reduce });
    page.PageError += (_, error) => { failed++; Console.WriteLine($"{chart}: {error}"); };
    await page.SetContentAsync($"<!doctype html><style>@font-face{{font-family:Inter;src:url(data:font/woff2;base64,{letters});font-weight:100 900}}body{{font-family:Inter;margin:0}}[data-slot=chart]{{width:320px;height:200px;font-size:12px;line-height:16px}}.recharts-legend-wrapper{{height:28px!important}}</style><div id=root></div>");
    await page.EvaluateAsync("() => document.fonts.load('12px Inter')");
    await page.AddScriptTagAsync(new() { Path = Path.Combine(work, "out.js") });
    await page.EvaluateAsync("name => window.show(name)", chart);
    // At rest: the same drawing five looks in a row.
    var svg = await page.EvaluateAsync<string>("async () => { let was = '', same = 0; while (same < 5) { await new Promise(r => setTimeout(r, 200)); const now = document.querySelector('svg.recharts-surface')?.outerHTML ?? ''; same = now && now === was ? same + 1 : 0; was = now; } return was; }");
    File.WriteAllText($"{Answers}/{chart}.svg", Regex.Replace(svg, @"\s*\n\s*", " ").Replace("><", ">\n<", StringComparison.Ordinal) + "\n");
    await page.CloseAsync();
}

foreach (var gone in Directory.EnumerateFiles(Answers, "*.svg").Where(f => !charts.Contains(Path.GetFileNameWithoutExtension(f))))
{
    File.Delete(gone);
}

File.WriteAllText($"{Answers}/VERSION", version + "\n");
Directory.Delete(work, recursive: true);
Console.WriteLine($"{charts.Length} charts by recharts {version}");
return failed == 0 ? 0 : 1;
