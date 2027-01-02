using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>What a browser posted by itself, by name and in its order.</summary>
internal sealed class PostedFields(IFormCollection form)
{
    /// <summary>The most fields a post may have.</summary>
    internal const int Most = 1024;

    // How many of a name's values have been handed out: two text fields of one name are told apart by their order, as the browser posts them.
    private readonly Dictionary<string, int> _taken = new(StringComparer.Ordinal);

    /// <summary>The sealed field.</summary>
    internal string? Stamp => form[FormData.StampField] is [{ Length: > 0 } only] ? only : null;

    /// <summary>Whether it holds no field at all.</summary>
    internal bool IsEmpty => form.Count == 0;

    /// <summary>Every value posted under <paramref name="name" />.</summary>
    internal string[] All(string name) => [.. form[name].Select(static value => value ?? "")];

    /// <summary>The next value of <paramref name="name" /> nobody has taken; null when there is none left.</summary>
    internal string? Next(string name)
    {
        var at = _taken.GetValueOrDefault(name);
        _taken[name] = at + 1;
        return form[name] is var all && at < all.Count ? all[at] ?? "" : null;
    }

    /// <summary>Hands the values out from the first again.</summary>
    internal void Again() => _taken.Clear();

    /// <summary>What a live submit of a form with <paramref name="controls" /> carries: only what that form draws, and never what is disabled.</summary>
    internal JsonObject Of(IReadOnlyList<PageControl> controls)
    {
        var said = new JsonObject();
        foreach (var name in controls.Where(static c => !c.IsDisabled && c.Type is not ("file" or "reset")).Select(static c => c.Name).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var all = All(name);
            if (all.Length > 0)
            {
                said[name] = all.Length == 1 ? all[0] : new JsonArray([.. all.Select(static value => (JsonNode)value)]);
            }
        }

        return said;
    }

    /// <summary>Reads the body, no further than <paramref name="maxBody" /> and <see cref="Most" />; null when it holds more, or is no form.</summary>
    internal static async Task<PostedFields?> ReadAsync(HttpContext context, int maxBody)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size && (size.MaxRequestBodySize is not { } allowed || allowed > maxBody))
        {
            size.MaxRequestBodySize = maxBody;
        }

        try
        {
            // What the app's own middleware has read is handed back as it is, so the limits are asked again below.
            var form = await context.Request.ReadFormAsync(
                new FormOptions { ValueCountLimit = Most, ValueLengthLimit = maxBody, MultipartBodyLengthLimit = maxBody, BufferBodyLengthLimit = maxBody },
                context.RequestAborted).ConfigureAwait(false);
            var chars = 0L;
            var fields = 0;
            foreach (var (name, values) in form)
            {
                fields += values.Count;
                chars += name.Length + values.Sum(static value => (long)(value?.Length ?? 0));
            }

            return fields > Most || chars > maxBody ? null : new PostedFields(form);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return null;
        }
    }
}
