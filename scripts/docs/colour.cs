#!/usr/bin/env -S dotnet run
#:package Microsoft.CodeAnalysis.CSharp.Workspaces
#:property PublishAot=false
#:include ../../src/Rask.Site.Kit/Code/CodeKey.cs
// Colours the code of the docs, so that nothing of a highlighter goes out with the site.
//   dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/colour.cs
// Reads every fenced block of the pages pages.cs writes (artifacts/docs/pages, artifacts/docs/components) and writes
// src/Rask.Site.Kit/Code/colours.txt: a line for each block, its key (CodeKey) and its colours as runs of a kind and a length,
// `k6_1s8`: a keyword of six characters, one not coloured, a string of eight. C# is classified by Roslyn's own classifier; shell, JSON, XML, CSS
// and JavaScript by the small lexers below. The page looks the runs up (Coloured); a block with no line is shown plain, and a test says which.
// The home page shows two whole files of its own: their runs go into src/Rask.Site.Frame/Home/colours.txt, each after its file's name and key.
//   --check   writes nothing and fails when the file is not what the pages say now (the follower runs it after it has written).
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Rask.Site.Kit;

var root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "Rask.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("No Rask.slnx above here.");
}

var check = args.Contains("--check");
var output = Path.Combine(root, "src/Rask.Site.Kit/Code/colours.txt");
var homeOutput = Path.Combine(root, "src/Rask.Site.Frame/Home/colours.txt");
var fence = new Regex("^(?<indent>[ \\t]*)```(?<language>[\\w#+.-]*)[^\\n]*\\n(?<code>.*?)\\n\\k<indent>```[ \\t]*$", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(2));
var quoted = "\"(\\\\.|[^\"\\\\\\n])*\"";
(Regex, char)[] ShellRules = [(R("(?<=^|\\s)#[^\\n]*"), 'c'), (R(quoted), 's'), (R("'[^'\\n]*'"), 's'), (R("\\b(if|then|else|elif|fi|for|while|do|done|case|esac|function|in|export)\\b"), 'k'), (R("\\$\\{?\\w+\\}?"), 'a'), (R("(?<=\\n|^|\\|\\s|&&\\s|;\\s)[A-Za-z][\\w.-]*"), 'k'), (R("(?<=\\s)--?[A-Za-z][\\w-]*"), 'a')];
(Regex, char)[] JsonRules = [(R("//[^\\n]*"), 'c'), (R(quoted + "(?=\\s*:)"), 'a'), (R(quoted), 's'), (R("-?\\d+(\\.\\d+)?([eE][+-]?\\d+)?"), 'n'), (R("\\b(true|false|null)\\b"), 'k')];
(Regex, char)[] XmlRules = [(R("<!--.*?-->"), 'c'), (R("(?<=</?)[A-Za-z_][\\w:.-]*"), 'g'), (R("(?<=\\s)[A-Za-z_:][\\w:.-]*(?==)"), 'a'), (R("(?<==)\"[^\"]*\"|(?<==)'[^']*'"), 's')];
(Regex, char)[] CssRules = [(R("/\\*.*?\\*/"), 'c'), (R(quoted), 's'), (R("'[^'\\n]*'"), 's'), (R("@[\\w-]+"), 'k'), (R("#[0-9a-fA-F]{3,8}\\b"), 'n'), (R("[\\w-]+(?=\\s*:)"), 'a'), (R("[.#][A-Za-z_][\\w-]*"), 'g'), (R("-?\\d*\\.?\\d+(px|rem|em|%|vh|vw|svh|s|ms)?\\b"), 'n')];
(Regex, char)[] JsRules = [(R("//[^\\n]*|/\\*.*?\\*/"), 'c'), (R(quoted + "|'(\\\\.|[^'\\\\\\n])*'|`(\\\\.|[^`\\\\])*`"), 's'), (R("\\b\\d+(\\.\\d+)?\\b"), 'n'), (R("\\b(const|let|var|function|return|if|else|for|while|import|from|export|default|class|extends|new|async|await|interface|type|typeof|true|false|null|undefined|this|of|in)\\b"), 'k'), (R("\\b[A-Z][A-Za-z0-9]*\\b"), 't')];
var blocks = new SortedDictionary<string, (string Language, string Text)>(StringComparer.Ordinal);
foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "artifacts/docs"), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
{
    foreach (Match match in fence.Matches(File.ReadAllText(file)))
    {
        if (CodeKey.Language(match.Groups["language"].Value) is not { } language)
        {
            continue;
        }

        var indent = match.Groups["indent"].Value;
        var code = string.Join('\n', match.Groups["code"].Value.Split('\n').Select(line => indent.Length > 0 && line.StartsWith(indent, StringComparison.Ordinal) ? line[indent.Length..] : line));
        var shown = CodeKey.Text(code);
        blocks[CodeKey.Of(language, shown)] = (language, shown);
    }
}

using var workspace = new AdhocWorkspace();
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(static p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal)).Select(static p => MetadataReference.CreateFromFile(p)).ToList();
var project = workspace.AddProject(Microsoft.CodeAnalysis.ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Create(), "docs", "docs", LanguageNames.CSharp,
    parseOptions: new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Parse, SourceCodeKind.Script), metadataReferences: references));

var text = new StringBuilder();
foreach (var (key, (language, code)) in blocks)
{
    var kinds = language switch
    {
        "cs" => await Roslyn(code),
        "sh" => Lex(code, ShellRules),
        "json" => Lex(code, JsonRules),
        "xml" => Lex(code, XmlRules),
        "css" => Lex(code, CssRules),
        _ => Lex(code, JsRules),
    };
    text.Append(key).Append(' ').Append(Runs(kinds)).Append('\n');
}

var home = new StringBuilder();
foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "tests/Rask.Site.Todo.Tests/Todos"), "*.cs").Order(StringComparer.Ordinal))
{
    var code = CodeKey.Text(File.ReadAllText(file));
    home.Append(Path.GetFileName(file)).Append(' ').Append(CodeKey.Of("cs", code)).Append(' ').Append(Runs(await Roslyn(code))).Append('\n');
}

foreach (var (to, now) in new[] { (output, text.ToString()), (homeOutput, home.ToString()) })
{
    if (File.Exists(to) && string.Equals(File.ReadAllText(to), now, StringComparison.Ordinal))
    {
        continue;
    }

    if (check)
    {
        Console.Error.WriteLine($"{Path.GetRelativePath(root, to)} is not what the code says now: dotnet run scripts/docs/pages.cs -- artifacts/docs && dotnet run scripts/docs/colour.cs");
        return 1;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
    File.WriteAllText(to, now);
}

Console.WriteLine($"{blocks.Count} block(s) coloured.");
return 0;

// One kind for each character: 'k' keyword, 's' string, 'e' escape, 'c' comment, 'n' number, 't' type, 'a' attribute or property, 'g' tag or selector, '_' none.
async Task<char[]> Roslyn(string code)
{
    var kinds = new string('_', code.Length).ToCharArray();
    var document = workspace.AddDocument(project.Id, "block.csx", SourceText.From(code));
    foreach (var span in await Classifier.GetClassifiedSpansAsync(document, new TextSpan(0, code.Length)))
    {
        var kind = span.ClassificationType switch
        {
            "keyword" or "keyword - control" or "preprocessor keyword" => 'k',
            "string" or "string - verbatim" => 's',
            "string - escape character" => 'e',
            "comment" or "excluded code" => 'c',
            var x when x.StartsWith("xml doc comment", StringComparison.Ordinal) => 'c',
            "number" => 'n',
            "class name" or "struct name" or "interface name" or "enum name" or "delegate name" or "record class name" or "record struct name" or "type parameter name" => 't',
            _ => '_',
        };
        if (kind != '_')
        {
            Array.Fill(kinds, kind, span.TextSpan.Start, span.TextSpan.Length);
        }
    }

    workspace.TryApplyChanges(workspace.CurrentSolution.RemoveDocument(document.Id));
    return kinds;
}

// Rules are tried in order at each place; the first that matches there colours its match.
char[] Lex(string code, (Regex Pattern, char Kind)[] rules)
{
    var kinds = new string('_', code.Length).ToCharArray();
    for (var at = 0; at < code.Length;)
    {
        var step = 1;
        foreach (var (pattern, kind) in rules)
        {
            var match = pattern.Match(code, at);
            if (match.Success && match.Index == at && match.Length > 0)
            {
                Array.Fill(kinds, kind, at, match.Length);
                step = match.Length;
                break;
            }
        }

        at += step;
    }

    return kinds;
}

static string Runs(char[] kinds)
{
    var runs = new StringBuilder();
    for (var from = 0; from < kinds.Length;)
    {
        var to = from;
        while (to < kinds.Length && kinds[to] == kinds[from])
        {
            to++;
        }

        runs.Append(kinds[from]).Append(to - from);
        from = to;
    }

    return runs.ToString();
}

Regex R(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
