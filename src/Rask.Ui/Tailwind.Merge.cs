using System.Text.RegularExpressions;

namespace Rask;

public static partial class Tailwind
{
    // STAND-IN, to be generated from tailwind-merge's own table: what it does to the classes of one element, for the kinds of class that meet here: the later of two that say one thing.
    private static string Merge(string classes)
    {
        string[] text = ["text-xs", "text-sm", "text-base", "text-lg", "text-xl", "text-2xl", "text-3xl", "text-[0.8rem]"];
        var kept = new List<(string Key, string Word)>();
        foreach (var word in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = 0;
            var depth = 0;
            for (var i = 0; i < word.Length; i++)
            {
                depth += word[i] is '[' or '(' ? 1 : word[i] is ']' or ')' ? -1 : 0;
                at = word[i] == ':' && depth == 0 ? i + 1 : at;
            }

            var (state, rest) = (word[..at] + (word.EndsWith('!') ? "!" : ""), word[at..].TrimEnd('!'));
            rest = rest.StartsWith("-m", StringComparison.Ordinal) ? rest[1..] : rest;
            var kind = rest.StartsWith("[--", StringComparison.Ordinal) ? rest[..rest.IndexOf(':', StringComparison.Ordinal)] : text.Contains(rest.Split('/')[0]) ? "text" : rest is "flex" or "inline-flex" or "grid" or "block" or "hidden" ? "display" : rest is "absolute" or "relative" or "fixed" or "static" ? "position"
                : Regex.Match(rest, "^(rounded|size|gap|whitespace|overflow-x|overflow-y|overflow|z|tracking|h|w|px|py|p|pl|pr|mx|my|mt|mb|ml|mr|m|leading|items|justify|min-w|max-w|top|right|shadow|opacity)-(?!.*(foreground))") is { Success: true } m && !Regex.IsMatch(rest, "^rounded-[tblrse]{1,2}-") ? m.Groups[1].Value
                : Regex.IsMatch(rest, @"^ring(-\d+|-\[\d+px\])?$") ? "ring" : Regex.IsMatch(rest, @"^border(-\d+)?$") ? "border": rest.StartsWith("bg-", StringComparison.Ordinal) && rest != "bg-clip-padding" && !rest.StartsWith("bg-blend-", StringComparison.Ordinal) ? "bg" : rest is "underline" or "no-underline" or "line-through" ? "decoration" : Regex.IsMatch(rest, "^font-(normal|medium|semibold|bold|light)$") ? "weight" : Regex.IsMatch(rest, "^border-(?![0-9trblxy]$|[trblxy]-)") ? "border-color" : Regex.IsMatch(rest, "^ring-(?![0-9]$)") ? "ring-color" : rest.StartsWith("text-", StringComparison.Ordinal) && rest is not ("text-balance" or "text-pretty" or "text-wrap" or "text-nowrap" or "text-ellipsis" or "text-left" or "text-center" or "text-right" or "text-start" or "text-end") ? "color" : rest;
            string[] over = kind == "text" ? ["text", "leading"] : kind == "p" ? ["p", "px", "py", "pl", "pr"] : kind == "m" ? ["m", "mx", "my", "mt", "mb", "ml", "mr"] : kind == "overflow" ? ["overflow", "overflow-x", "overflow-y"] : kind == "gap" ? ["gap", "gap-x", "gap-y"] : kind == "px" ? ["px", "pl", "pr"] : kind == "border" ? ["border", "border-t", "border-b", "border-l", "border-r"] : kind == "mx" ? ["mx", "ml", "mr"] : kind == "size" ? ["size", "w", "h"] : Regex.IsMatch(rest, @"^flex-(\d+|auto|initial|none)$") ? [kind, "shrink-0", "shrink", "grow-0", "grow"] : rest.StartsWith("line-clamp-", StringComparison.Ordinal) ? [rest, "display", "overflow"] : [kind];
            kept.RemoveAll(k => over.Any(o => k.Key == state + "|" + o));
            kept.Add((state + "|" + kind, word));
        }

        return string.Join(' ', kept.Select(static k => k.Word));
    }
}
