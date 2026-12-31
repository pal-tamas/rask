#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// Keeps the kit's compiled sheet to what stands inside [data-kit], so the site can serve it beside Rask.Old's.
//   dotnet run scripts/docs/kit-css.cs -- <compiled sheet> <where to write>
// What a sheet can only say for the whole page (registered properties, keyframes, shadcn's colours, whose names Rask.Old has none of) stays for the whole
// page. Every other rule goes into the layer `kit`, under :where([data-kit]), which adds nothing to its weight.
using System.Text;

const string Inside = ":where([data-kit])";
var (whole, inside) = (new StringBuilder(), new StringBuilder());
foreach (var (head, body) in Rules(File.ReadAllText(args[0])))
{
    switch (head)
    {
        case ['@', ..] when head.StartsWith("@layer", StringComparison.Ordinal) && body is null:
            break; // the order of the layers: said below
        case "@layer theme":
            foreach (var (selector, says) in Rules(body!))
            {
                _ = selector.Replace(" ", "", StringComparison.Ordinal) switch
                {
                    ":root,:host" => inside.Append($"& {{{says}}}\n"), // Tailwind's theme goes by the names Rask.Old's has
                    ":root" or ".dark" => whole.Append($"@layer theme {{ {selector} {{{says}}} }}\n"),
                    _ => throw new NotSupportedException($"kit-css.cs has no line for {selector} in the theme: is it the page's or the kit's?"),
                };
            }

            break;
        case "@layer base" or "@layer components" or "@layer utilities":
        case var _ when head[0] != '@' || head.StartsWith("@media", StringComparison.Ordinal) || head.StartsWith("@supports", StringComparison.Ordinal):
            inside.Append($"{head} {{{body}}}\n");
            break;
        case var _ when head == "@layer properties" || head.StartsWith("@property ", StringComparison.Ordinal) || head.StartsWith("@keyframes ", StringComparison.Ordinal):
            whole.Append($"{head} {{{body}}}\n");
            break;
        default:
            throw new NotSupportedException($"kit-css.cs has no line for {head}: is it the page's or the kit's?");
    }
}

var sheet = $"/* Written by scripts/docs/kit-css.cs in every build. */\n@layer kit.base, kit.components, kit.utilities;\n{whole}@layer kit {{\n{Inside} {{\n{inside}}}\n}}\n";
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
if (!File.Exists(args[1]) || File.ReadAllText(args[1]) != sheet)
{
    File.WriteAllText(args[1], sheet);
}

// The rules a sheet or a block has at its own level: what stands before the brace and what stands in it; a statement has no body.
static IEnumerable<(string Head, string? Body)> Rules(string css)
{
    var (from, at) = (0, 0);
    while (at < css.Length)
    {
        if (css.AsSpan(at).StartsWith("/*"))
        {
            at = css.IndexOf("*/", at, StringComparison.Ordinal) + 2;
            from = css[from..at].TrimStart().StartsWith("/*", StringComparison.Ordinal) ? at : from;
        }
        else if (css[at] == ';')
        {
            yield return (css[from..at].Trim(), null);
            from = ++at;
        }
        else if (css[at] == '{')
        {
            var end = End(css, at);
            yield return (css[from..at].Trim(), css[(at + 1)..end]);
            from = at = end + 1;
        }
        else
        {
            at = Past(css, at);
        }
    }
}

static int End(string css, int open)
{
    var depth = 0;
    for (var at = open; ;)
    {
        depth += css[at] == '{' ? 1 : css[at] == '}' ? -1 : 0;
        if (depth == 0)
        {
            return at;
        }

        at = css.AsSpan(at).StartsWith("/*") ? css.IndexOf("*/", at, StringComparison.Ordinal) + 2 : Past(css, at);
    }
}

// Past one character: an escaped one with its backslash, a string as a whole.
static int Past(string css, int at)
{
    if (css[at] is not ('"' or '\''))
    {
        return at + (css[at] == '\\' ? 2 : 1);
    }

    var quote = css[at++];
    while (css[at] != quote)
    {
        at += css[at] == '\\' ? 2 : 1;
    }

    return at + 1;
}
