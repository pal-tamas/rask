#:package Microsoft.CodeAnalysis.CSharp.Workspaces
#:property PublishAot=false
#:property ImportDirectoryBuildTargets=false

// The formatting check, over every .cs file under src and tests, in well under a minute: no solution is loaded and nothing is compiled.
//
//   dotnet format whitespace --folder   indents, spaces, braces, line ends, the last line's, the encoding
//   IMPORTS                             the order of the using directives, by Roslyn's own sorter: neither the build nor the pass above says it
//   WHITESPACE                          what stands in an `#if`: without a project no symbol is set, and the pass above leaves that code as text
//
// The code-style rules are the build's (EnforceCodeStyleInBuild), and the analyzers' too. `dotnet format` over the solution says nothing beside
// these three, and compiled every project a change touched to say it: ten minutes of a change's build job, and of every analyzer shard.
//
// Usage:  dotnet run scripts/format.cs            check: exit 2 when a file is not as it should be, each named
//         dotnet run scripts/format.cs -- --fix   write them

using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

var fix = args.Contains("--fix");
// With the slash: `--include src` is taken for a file of that name, and checks nothing.
string[] folders = ["src/", "tests/"];
// What becomes a new app, and is formatted by that app's own rules.
string[] templates = ["src/Rask.Templates/server/", "src/Rask.Templates/wasm/"];
using var spaces = Process.Start("dotnet", ["format", "whitespace", ".", "--folder", .. fix ? Array.Empty<string>() : ["--verify-no-changes"], "--include", .. folders, "--exclude", .. templates, "**/obj/", "**/bin/"]); // and not what a build left there
if (fix)
{
    await spaces.WaitForExitAsync(); // it writes the files read below
}

var config = Path.GetFullPath(".editorconfig");
using var workspace = new AdhocWorkspace();
var rules = SourceText.From(await File.ReadAllTextAsync(config));
var wrong = 0;
foreach (var file in await Files())
{
    var path = Path.GetFullPath(file);
    SourceText text;
    using (var stream = File.OpenRead(path))
    {
        text = SourceText.From(stream);
    }

    var now = await Said("IMPORTS", file, text, await Formatter.OrganizeImportsAsync(Read(path, text, [])));
    // Every symbol the file asks about set at once, and each alone: both sides of each `#if` are read as code in one of them, or in the folder pass.
    string[] asked = [.. text.Lines.Select(static line => Asks().Match(line.ToString())).Where(static ask => ask.Success)
        .SelectMany(static ask => Symbol().Matches(ask.Groups[1].Value)).Select(static symbol => symbol.Value).Distinct(StringComparer.Ordinal)];
    string[][] sets = asked.Length switch { 0 => [], 1 => [asked], _ => [asked, .. asked.Select(static symbol => new[] { symbol })] };
    foreach (var set in sets)
    {
        now = await Said("WHITESPACE", file, now, await Formatter.FormatAsync(Read(path, now, set)));
    }

    if (fix && !now.ContentEquals(text))
    {
        await using var writer = new StreamWriter(path, append: false, text.Encoding ?? new System.Text.UTF8Encoding(false));
        now.Write(writer);
    }
}

await spaces.WaitForExitAsync();
return fix || (wrong == 0 && spaces.ExitCode == 0) ? 0 : 2;

// What git knows and the disk still has.
async Task<IEnumerable<string>> Files()
{
    using var git = Process.Start(new ProcessStartInfo("git", ["ls-files", "--cached", "--others", "--exclude-standard", "--", .. folders.Select(static folder => folder + "*.cs")]) { RedirectStandardOutput = true })!;
    var named = await git.StandardOutput.ReadToEndAsync();
    await git.WaitForExitAsync();
    return named.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(file => File.Exists(file) && !templates.Any(template => file.StartsWith(template, StringComparison.Ordinal)));
}

Document Read(string path, SourceText text, string[] set) =>
    workspace.CurrentSolution.AddProject("files", "files", LanguageNames.CSharp)
        .WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: set))
        .AddAnalyzerConfigDocument(config, rules, filePath: config).Project
        .AddDocument(path, text, filePath: path);

async Task<SourceText> Said(string what, string file, SourceText before, Document after)
{
    var right = await after.GetTextAsync();
    if (right.ContentEquals(before))
    {
        return before;
    }

    wrong++;
    var same = 0;
    while (same < before.Length && same < right.Length && before[same] == right[same])
    {
        same++;
    }

    var at = before.Lines.GetLinePosition(same);
    Console.Error.WriteLine($"{file}({at.Line + 1},{at.Character + 1}): error {what}: {(what is "IMPORTS" ? "Fix imports ordering." : "Fix whitespace formatting.")}");
    return right;
}

partial class Program
{
    [GeneratedRegex(@"^\s*#(?:el)?if\s+(.*)$")]
    private static partial Regex Asks();

    [GeneratedRegex(@"\b(?!true\b|false\b)[A-Za-z_]\w*")]
    private static partial Regex Symbol();
}
