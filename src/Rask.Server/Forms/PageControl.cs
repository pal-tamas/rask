using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rask.Server.Forms;

/// <summary>One control of a form as a page drew it, and what a browser without the page's runtime posts for it.</summary>
internal sealed record PageControl
{
    /// <summary><c>input</c>, <c>select</c>, <c>textarea</c> or <c>button</c>.</summary>
    internal required string Tag { get; init; }

    /// <summary>An input's or a button's type; <c>text</c> and <c>submit</c> where none is written.</summary>
    internal required string Type { get; init; }

    /// <summary>The name it posts under; null and it posts nothing.</summary>
    internal string? Name { get; init; }

    /// <summary>What it held as it was drawn.</summary>
    internal string Value { get; init; } = "";

    internal bool IsChecked { get; init; }

    internal bool IsDisabled { get; init; }

    internal bool IsMultiple { get; init; }

    internal bool IsInvalid { get; init; }

    /// <summary>Its text is never written into an answer: a password, a code.</summary>
    internal bool IsSecret { get; init; }

    /// <summary>A select's options, in the order of the page.</summary>
    internal IReadOnlyList<PageOption> Options { get; init; } = [];

    /// <summary>The handler that hears each key, and the one that hears a change.</summary>
    internal string? OnInput { get; init; }

    internal string? OnChange { get; init; }

    /// <summary>A press on it runs something of the app's, or asks first: a browser alone does neither.</summary>
    internal bool NeedsTheRuntime { get; init; }

    /// <summary>Where its markup begins in the page.</summary>
    internal int At { get; init; }

    internal bool IsBox => Type is "checkbox" or "radio" && Tag is "input";

    /// <summary>It has a value the reader gives, which a post names.</summary>
    internal bool TakesAValue => Name is { Length: > 0 } && !IsDisabled && Tag is not "button" && Type is not ("submit" or "button" or "reset" or "image" or "file");

    private bool IsPicker => Tag is "select";

    // What the browser shows as picked: what the page marked, or, in a list of one, the first that can be.
    private string[] Picked()
    {
        string[] marked = [.. Options.Where(static option => option.IsSelected).Select(static option => option.Value)];
        if (IsMultiple)
        {
            return marked;
        }

        return marked.Length > 0 ? [marked[^1]] : [.. Options.Where(static option => !option.IsDisabled).Take(1).Select(static option => option.Value)];
    }

    /// <summary>The events a reader's change makes on a live page, for what was posted; none where the post says what the page drew.</summary>
    internal IEnumerable<JsonObject> Events(PostedFields posted)
    {
        if (!TakesAValue)
        {
            yield break;
        }

        var sent = posted.All(Name!);
        string value;
        string[]? values = null;
        if (IsBox)
        {
            var isChecked = sent.Contains(Value, StringComparer.Ordinal);
            if (isChecked == IsChecked || (Type is "radio" && !isChecked))
            {
                yield break; // a radio let go for another has nothing to say: the one now chosen does
            }

            value = Type is "radio" ? Value : BoxSaid(isChecked);
        }
        else if (IsPicker)
        {
            var before = Picked();
            values = [.. Options.Where(option => !option.IsDisabled && sent.Contains(option.Value, StringComparer.Ordinal)).Select(static option => option.Value)];
            if (before.SequenceEqual(values, StringComparer.Ordinal) || (values.Length == 0 && !IsMultiple))
            {
                yield break;
            }

            value = values.Length > 0 ? values[0] : "";
        }
        else if (posted.Next(Name!) is { } text && !string.Equals(Plain(text), Plain(Value), StringComparison.Ordinal))
        {
            value = Plain(text);
        }
        else
        {
            yield break;
        }

        if (OnInput is { } hears)
        {
            yield return new JsonObject { ["id"] = hears, ["type"] = "input", ["value"] = value };
        }

        if (OnChange is { } takes)
        {
            var change = new JsonObject { ["id"] = takes, ["type"] = "change", ["value"] = value };
            if (IsMultiple && IsPicker)
            {
                change["values"] = JsonSerializer.SerializeToNode(values);
            }

            yield return change;
        }
    }

    private static string BoxSaid(bool isChecked) => isChecked ? "true" : "false";

    // A browser posts a line's end as two characters, and holds it as one.
    internal static string Plain(string text) => text.ReplaceLineEndings("\n");
}
