#:property PublishAot=false
// The follower of shadcn (scripts/upstream/followers.json): its newest files, and everything Rask makes of them, with nobody asked.
//   dotnet run scripts/shadcn/follow.cs
//   dotnet run scripts/shadcn/follow.cs -- --check   nothing is kept; 1 when the newest is not what the tree has
// 1. fetch.cs takes the files. None moved: that is all.
// 2. recharts.cs asks recharts for its drawings anew, where shadcn's charts are of another version of it.
// 3. generate.cs writes the parts, their looks, icons, scripts, comments, examples, pages and the kit's lines of llms.txt. What it does not know
//    (a new component, a class, a sentence, an example that says something new) stops it by name before it writes anything.
// 4. charts.cs holds the chart engine to recharts, and what is public in the kit now is recorded.
// Exit 75 when shadcn did not answer, 1 when something stopped: what it said last names it.
using System.Diagnostics;

const int Unanswered = 75;
var check = args is ["--check"];
var before = Files();
try
{
    if (Script("fetch.cs") is not 0 and var unfetched)
    {
        return check && unfetched == Unanswered ? 0 : unfetched;
    }

    if (!before.Any(static f => f.Key.EndsWith("/snapshot.json", StringComparison.Ordinal) && !File.ReadAllBytes(f.Key).AsSpan().SequenceEqual(f.Value)))
    {
        return 0;
    }

    if (check)
    {
        Console.WriteLine("shadcn moved: dotnet run scripts/shadcn/follow.cs");
        return 1;
    }

    // The TypeScript is taken apart by the esbuild Rask's own build fetches and verifies.
    var esbuild = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/typescript/esbuild");
    if ((!Directory.Exists(esbuild) || !Directory.EnumerateFiles(esbuild, "esbuild*", SearchOption.AllDirectories).Any()) && Run("dotnet", "build", "src/Rask.Core/Rask.Core.csproj", "-c", "Release", "--nologo", "-v", "q", "-p:RunAnalyzers=false") is not 0 and var unbuilt)
    {
        return unbuilt;
    }

    var drawn = File.ReadAllText("scripts/shadcn/recharts/VERSION").Trim();
    var asked = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText("scripts/shadcn/snapshot/snapshot.json"))!["recharts"]!.GetValue<string>();
    if (drawn != asked && Script("recharts.cs") is not 0 and var undrawn)
    {
        return undrawn;
    }

    if (Script("generate.cs") is not 0 and var stopped)
    {
        return stopped;
    }

    if (Script("charts.cs") is not 0 and var differs)
    {
        return differs;
    }

    return Directory.Exists("src/Rask.Ui/PublicAPI") ? Run("scripts/public-api/record.py", "src/Rask.Ui") : 0;
}
finally
{
    if (check)
    {
        foreach (var (file, bytes) in before)
        {
            File.WriteAllBytes(file, bytes);
        }

        foreach (var made in Files().Keys.Except(before.Keys, StringComparer.Ordinal))
        {
            File.Delete(made);
        }
    }
}

static Dictionary<string, byte[]> Files() => Directory.EnumerateFiles("scripts/shadcn/snapshot", "*", SearchOption.AllDirectories).ToDictionary(static f => f.Replace('\\', '/'), File.ReadAllBytes, StringComparer.Ordinal);

static int Script(string name) => Run("dotnet", "run", "scripts/shadcn/" + name);

static int Run(string command, params string[] arguments)
{
    Console.WriteLine($"==> {command} {string.Join(' ', arguments)}");
    using var process = Process.Start(new ProcessStartInfo(command, arguments))!;
    process.WaitForExit();
    return process.ExitCode;
}
