// Reading shadcn's TypeScript: shared by the parts (generate.cs), the examples (examples.cs) and the pages (docs.cs).
using System.Diagnostics;
using System.Text.RegularExpressions;
using Acornima;
using Acornima.Ast;
using Acornima.Jsx;
using Acornima.Jsx.Ast;

internal static class Jsx
{
    private static readonly Lazy<string> Binary = new(Esbuild);

    // Words as a C# literal: several lines as they stand, one with a terminal's marks in it line by line.
    public static string Said(string text) => text.Trim('\n').Contains('\n', StringComparison.Ordinal)
        ? text.Contains('\e', StringComparison.Ordinal) ? string.Join(" +\n    ", Regex.Split(text, "(?<=\n)").Where(static l => l.Length > 0).Select(Quoted)) : $"\"\"\"\n    {Indented(text, 4)}\n    \"\"\""
        : Quoted(text);

    private static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\e", "\\e", StringComparison.Ordinal) + "\"";

    public static string Indented(string code, int by) => Regex.Replace(code, @"\n(?!\n|\z)", "\n" + new string(' ', by));

    public static string Key(Node property) => property is Property p ? p.Key switch { Identifier i => i.Name, Literal l => (string)l.Value!, _ => "" } : "";

    public static string? Text(Node? node) => node switch
    {
        Literal { Value: string text } => text,
        TemplateLiteral { Expressions.Count: 0, Quasis: [var only] } => only.Value.Cooked,
        _ => null,
    };

    public static string Name(JsxElement element) => element.OpeningElement.Name switch
    {
        JsxIdentifier i => i.Name,
        JsxMemberExpression m => ((JsxIdentifier)m.Object).Name + "." + m.Property.Name,
        _ => "?",
    };

    public static Node? Attribute(JsxElement element, string name) =>
        element.OpeningElement.Attributes.OfType<JsxAttribute>().FirstOrDefault(a => a.Name is JsxIdentifier i && i.Name == name)?.Value is { } value
            ? value is JsxExpressionContainer { Expression: var inner } ? inner : value
            : null;

    public static string Kebab(string name) => Regex.Replace(name, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

    public static string Pascal(string name) => string.Concat(name.Split('-', '_').Select(static w => w.Length == 0 ? "" : char.ToUpperInvariant(w[0]) + w[1..]));

    public static string[] Words(string classes) => classes.Split((char[])[' ', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);

    public static void Walk(Node node, List<JsxElement> into)
    {
        if (node is JsxElement element)
        {
            into.Add(element);
        }

        foreach (var child in node.ChildNodes)
        {
            if (child is not null)
            {
                Walk(child, into);
            }
        }
    }

    // esbuild takes the types out and leaves the JSX; Acornima reads the rest.
    public static Acornima.Ast.Module Parse(string source)
    {
        using var process = Process.Start(new ProcessStartInfo(Binary.Value, "--jsx=preserve --loader=tsx --charset=utf8") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        process.StandardInput.Write(source);
        process.StandardInput.Close();
        var script = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new NotSupportedException("can't be read: " + process.StandardError.ReadToEnd());
        }

        return new JsxParser(new JsxParserOptions()).ParseModule(script);
    }

    private static string Esbuild()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".rask/typescript/esbuild");
        return (Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "esbuild", SearchOption.AllDirectories).Order(StringComparer.Ordinal).LastOrDefault() : null)
               ?? throw new FileNotFoundException("esbuild is not in ~/.rask yet: build src/Rask.Core once, which fetches and verifies it.");
    }
}
