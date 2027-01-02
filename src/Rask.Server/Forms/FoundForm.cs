using System.Reflection;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>A form in the frames of a page, as far as it takes to know whether the browser alone can send it.</summary>
internal sealed class FoundForm
{
    private const string SubmitMark = "data-rask-on-submit";

    private FoundForm(int at, string submit, string? id, string? name, MethodInfo takes, Type? over, int[] above)
    {
        (At, Submit, Id, Name, Takes, Over, Above) = (at, submit, id, name, takes, over, above);
    }

    internal int At { get; }

    /// <summary>The id of its submit's handler.</summary>
    internal string Submit { get; }

    internal string? Id { get; }

    internal string? Name { get; }

    /// <summary>The app's own method that takes the submit.</summary>
    internal MethodInfo Takes { get; }

    /// <summary>The type of its model.</summary>
    internal Type? Over { get; }

    /// <summary>The elements it stands in, the outermost first.</summary>
    internal int[] Above { get; }

    /// <summary>The names its fields post under, in their order.</summary>
    internal List<string> Names { get; } = [];

    /// <summary>Its controls that stand elsewhere on the page and name it.</summary>
    internal List<int>? Elsewhere { get; private set; }

    /// <summary>Something in it needs the page's runtime.</summary>
    internal bool CantGo { get; private set; }

    /// <summary>What it is, as two that look alike are found by.</summary>
    internal ulong QuickLook { get; set; }

    /// <summary>What it is, as its stamp says it.</summary>
    internal UInt128 Look { get; set; }

    /// <summary>The form at <paramref name="at" />, or null for one the browser can't send alone: asked from what costs least, and no further than the first no.</summary>
    internal static FoundForm? Read(ReadOnlySpan<RenderFrame> frames, int at, List<int> above, Component view)
    {
        if (frames.Attribute(at, SubmitMark) is not { } submit || frames.Attribute(at, "action") is not null || frames.Attribute(at, "data-rask-confirm") is not null
            || !string.Equals(frames.Attribute(at, "method"), "post", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (var parent in above)
        {
            if (frames.IsRow(parent) || (frames[parent].Name is "fieldset" && frames.Attribute(parent, "disabled") is not null))
            {
                return null;
            }
        }

        var over = view.PostedFormOf(submit);
        if ((over is null ? AppHandler.MethodOf(view.HandlerOf(submit)) : over.Takes) is not { } takes)
        {
            return null; // nothing of the app's takes it
        }

        var form = new FoundForm(at, submit, frames.Attribute(at, "id"), frames.Attribute(at, "name"), takes, over?.Over, [.. above]);
        var behind = frames.Behind(at);
        for (var i = at + 1; i < behind && !form.CantGo; i++)
        {
            ref readonly var frame = ref frames[i];
            if (frames.IsControl(i))
            {
                if (form.Owns(frames, i))
                {
                    form.Add(frames, i);
                }
            }
            else if (frame.Opaque || (frame.Kind == RenderFrameKind.Raw && frame.Name is { } markup && HoldsAControl(markup)))
            {
                form.CantGo = true; // a field no frame tells of
            }
        }

        return form.CantGo ? null : form;
    }

    /// <summary>Whether the control at <paramref name="at" />, inside this form, is this form's: it may name another.</summary>
    internal bool Owns(ReadOnlySpan<RenderFrame> frames, int at) => frames.Attribute(at, "form") is not { } named || string.Equals(named, Id, StringComparison.Ordinal);

    /// <summary>A control of its own that stands elsewhere on the page.</summary>
    internal void AddElsewhere(ReadOnlySpan<RenderFrame> frames, int at)
    {
        (Elsewhere ??= []).Add(at);
        Add(frames, at);
    }

    private void Add(ReadOnlySpan<RenderFrame> frames, int at)
    {
        var type = PageControls.TypeOf(frames, at);
        if (type is "file" || (PageControls.NeedsTheRuntime(frames, at, type) && frames.Attribute(at, "disabled") is null && !frames.IsInADisabledFieldset(At, at)))
        {
            CantGo = true;
            return;
        }

        if (frames.Attribute(at, "name") is { } name && !Names.Contains(name))
        {
            Names.Add(name);
        }
    }

    private static bool HoldsAControl(string markup) =>
        markup.Contains("<input", StringComparison.OrdinalIgnoreCase) || markup.Contains("<select", StringComparison.OrdinalIgnoreCase)
        || markup.Contains("<textarea", StringComparison.OrdinalIgnoreCase) || markup.Contains("<button", StringComparison.OrdinalIgnoreCase);
}
