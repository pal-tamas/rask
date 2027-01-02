using System.Text;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>Reads what stands in a form, for a post that fills it.</summary>
internal static class PageControls
{
    /// <summary>The controls of <paramref name="form" /> in the order of the page.</summary>
    /// <param name="frames">The page.</param>
    /// <param name="form">The form.</param>
    /// <param name="moved">How much further on the markup stands than its frames say.</param>
    internal static List<PageControl> Read(ReadOnlySpan<RenderFrame> frames, FoundForm form, int moved)
    {
        List<int> places = [.. form.Elsewhere ?? []];
        for (var i = form.At + 1; i < frames.Behind(form.At); i++)
        {
            if (frames.IsControl(i) && form.Owns(frames, i))
            {
                places.Add(i);
            }
        }

        places.Sort();
        List<PageControl> controls = [];
        foreach (var at in places)
        {
            controls.Add(Read(frames, at, moved));
        }

        return controls;
    }

    /// <summary>The type of the control at <paramref name="at" />: <c>text</c> and <c>submit</c> where none is written.</summary>
    internal static string TypeOf(ReadOnlySpan<RenderFrame> frames, int at)
    {
        if (frames[at].Name is "select" or "textarea")
        {
            return "text";
        }

        return frames.Attribute(at, "type")?.ToLowerInvariant() ?? (frames[at].Name is "button" ? "submit" : "text");
    }

    /// <summary>Whether a press on it runs something of the app's, or asks first: a browser alone does neither.</summary>
    internal static bool NeedsTheRuntime(ReadOnlySpan<RenderFrame> frames, int at, string type)
    {
        if (type is not ("submit" or "image"))
        {
            return false;
        }

        for (var i = at + 1; i < frames.Length && frames[i].Kind == RenderFrameKind.Attribute; i++)
        {
            if (frames[i].Name is { } name && (name is "data-rask-confirm"
                || (name.StartsWith("data-rask-on-", StringComparison.Ordinal) && !name.StartsWith("data-rask-on-pointer", StringComparison.Ordinal))))
            {
                return true;
            }
        }

        return false;
    }

    private static PageControl Read(ReadOnlySpan<RenderFrame> frames, int at, int moved)
    {
        var tag = frames[at].Name!;
        var type = TypeOf(frames, at);
        return new PageControl
        {
            Tag = tag,
            Type = type,
            Name = frames.Attribute(at, "name"),
            Value = tag is "textarea" ? TextOf(frames, at) : frames.Attribute(at, "value") ?? Unsaid(type),
            IsChecked = frames.Attribute(at, "checked") is not null,
            IsDisabled = frames.Attribute(at, "disabled") is not null || frames.IsInADisabledFieldset(0, at),
            IsMultiple = frames.Attribute(at, "multiple") is not null,
            IsInvalid = frames.Attribute(at, "aria-invalid") is "true",
            IsSecret = type is "password" || frames.Attribute(at, "data-rask-secret") is not null,
            Options = tag is "select" ? OptionsOf(frames, at, moved) : [],
            OnInput = frames.Attribute(at, "data-rask-on-input"),
            OnChange = frames.Attribute(at, "data-rask-on-change"),
            At = frames[at].HtmlStart + moved,
        };
    }

    private static string Unsaid(string type) => type is "checkbox" or "radio" ? "on" : "";

    private static List<PageOption> OptionsOf(ReadOnlySpan<RenderFrame> frames, int select, int moved)
    {
        List<PageOption> options = [];
        var shutUntil = 0; // inside a disabled group
        for (var i = select + 1; i < frames.Behind(select); i++)
        {
            if (frames[i].Kind != RenderFrameKind.Element)
            {
                continue;
            }

            var isDisabled = frames.Attribute(i, "disabled") is not null;
            if (frames[i].Name is "optgroup" && isDisabled)
            {
                shutUntil = frames.Behind(i);
            }
            else if (frames[i].Name is "option")
            {
                options.Add(new PageOption(frames.Attribute(i, "value") ?? TextOf(frames, i).Trim(), frames[i].HtmlStart + moved, frames.Attribute(i, "selected") is not null, isDisabled || i < shutUntil));
            }
        }

        return options;
    }

    private static string TextOf(ReadOnlySpan<RenderFrame> frames, int at)
    {
        var text = new StringBuilder();
        for (var i = at + 1; i < frames.Behind(at); i++)
        {
            if (frames[i].Kind is RenderFrameKind.Text or RenderFrameKind.Raw)
            {
                text.Append(frames[i].Name);
            }
        }

        return text.ToString();
    }
}
