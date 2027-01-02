using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>What is asked of an element in the frames of a page.</summary>
internal static class FrameReading
{
    /// <summary>The index behind the element at <paramref name="at" /> and everything in it.</summary>
    internal static int Behind(this ReadOnlySpan<RenderFrame> frames, int at) => at + Math.Max(1, frames[at].SubtreeLength);

    /// <summary>The value of the attribute <paramref name="name" /> of the element at <paramref name="at" />; empty for one without a value, null for none.</summary>
    internal static string? Attribute(this ReadOnlySpan<RenderFrame> frames, int at, string name)
    {
        for (var i = at + 1; i < frames.Length && frames[i].Kind == RenderFrameKind.Attribute; i++)
        {
            if (string.Equals(frames[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return frames[i].Value ?? "";
            }
        }

        return null;
    }

    /// <summary>Whether a control a form holds stands at <paramref name="at" />.</summary>
    internal static bool IsControl(this ReadOnlySpan<RenderFrame> frames, int at) =>
        frames[at].Kind == RenderFrameKind.Element && frames[at].Name is "input" or "select" or "textarea" or "button";

    /// <summary>Whether the element at <paramref name="at" /> is a row of a table or of a list.</summary>
    internal static bool IsRow(this ReadOnlySpan<RenderFrame> frames, int at) =>
        frames[at].Name is "tr" or "li" || frames.Attribute(at, "role") is "row" or "listitem" or "option";

    /// <summary>
    ///     Whether what the element at <paramref name="at" /> says changes by itself: a text box's text, which is a value and the reader's to change, the rows of a list
    ///     or a table, a time, and whatever announces itself.
    /// </summary>
    internal static bool ChangesByItself(this ReadOnlySpan<RenderFrame> frames, int at)
    {
        if (frames[at].Name is "textarea" or "tr" or "li" or "time" or "script" or "style" or "output")
        {
            return true;
        }

        for (var i = at + 1; i < frames.Length && frames[i].Kind == RenderFrameKind.Attribute; i++)
        {
            if (frames[i].Name is "aria-live" || (frames[i].Name is "role" && frames[i].Value is "status" or "alert" or "timer" or "log" or "marquee"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the control at <paramref name="at" /> stands in a disabled fieldset that begins at <paramref name="from" /> or behind it, outside the first legend of it.</summary>
    internal static bool IsInADisabledFieldset(this ReadOnlySpan<RenderFrame> frames, int from, int at)
    {
        var i = from;
        while (i < at)
        {
            if (frames[i].Kind != RenderFrameKind.Element)
            {
                i++;
                continue;
            }

            var behind = frames.Behind(i);
            if (behind <= at)
            {
                i = behind;
                continue;
            }

            if (frames[i].Name is "fieldset" && frames.Attribute(i, "disabled") is not null && !IsInItsFirstLegend(frames, i, behind, at))
            {
                return true;
            }

            i++;
        }

        return false;
    }

    private static bool IsInItsFirstLegend(ReadOnlySpan<RenderFrame> frames, int fieldset, int behind, int at)
    {
        var i = fieldset + 1;
        while (i < behind)
        {
            if (frames[i].Kind == RenderFrameKind.Element && frames[i].Name is "legend")
            {
                return at > i && at < frames.Behind(i);
            }

            i = frames[i].Kind == RenderFrameKind.Element ? frames.Behind(i) : i + 1;
        }

        return false;
    }
}
