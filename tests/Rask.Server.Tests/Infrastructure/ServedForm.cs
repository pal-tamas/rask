using System.Net;
using System.Text.RegularExpressions;

namespace Rask.Server.Tests.Infrastructure;

/// <summary>A form as a browser holds it: its fields and what each says.</summary>
internal sealed partial record ServedForm(string? Stamp, Dictionary<string, string> Fields)
{
    public string this[string name] => Fields.GetValueOrDefault(name, "");

    public ServedForm Set(string name, string value)
    {
        Fields[name] = value;
        return this;
    }

    public IEnumerable<KeyValuePair<string, string>> Posts() => Stamp is null ? Fields : Fields.Append(new("__rask", Stamp));

    public static ServedForm In(string html, string id)
    {
        var form = Regex.Match(html, $"<form[^>]*id=\"{id}\".*?</form>", RegexOptions.Singleline, TimeSpan.FromSeconds(5)).Value;
        Assert.NotEqual("", form);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        string? stamp = null;
        foreach (Match input in Inputs().Matches(form))
        {
            var tag = input.Value;
            var (name, type, value) = (Of(tag, "name"), Of(tag, "type"), Of(tag, "value"));
            if (name is "__rask")
            {
                stamp = value;
            }
            else if (name is not null && (type is not ("checkbox" or "radio") || Checked().IsMatch(tag)))
            {
                fields[name] = value ?? (type is "checkbox" ? "on" : "");
            }
        }

        foreach (Match select in Selects().Matches(form))
        {
            fields[Of(select.Value, "name")!] = Of(Selected().Match(select.Value).Value, "value")!;
        }

        foreach (Match text in Texts().Matches(form))
        {
            var said = WebUtility.HtmlDecode(text.Groups[1].Value);
            fields[Of(text.Value, "name")!] = said.StartsWith('\n') ? said[1..] : said;
        }

        return new ServedForm(stamp, fields);
    }

    private static string? Of(string tag, string name) =>
        Regex.Match(tag, $" {name}=\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(5)) is { Success: true } found ? WebUtility.HtmlDecode(found.Groups[1].Value) : null;

    [GeneratedRegex("<input[^>]*>", RegexOptions.None, 5000)]
    private static partial Regex Inputs();

    [GeneratedRegex("<select.*?</select>", RegexOptions.Singleline, 5000)]
    private static partial Regex Selects();

    [GeneratedRegex("<option[^>]* selected[^>]*>", RegexOptions.None, 5000)]
    private static partial Regex Selected();

    [GeneratedRegex("<textarea[^>]*>(.*?)</textarea>", RegexOptions.Singleline, 5000)]
    private static partial Regex Texts();

    [GeneratedRegex(" checked[ />]", RegexOptions.None, 5000)]
    private static partial Regex Checked();
}
