using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>Reads the forms of a page that was just drawn, off the frames of its render.</summary>
/// <remarks>
///     <para>
///         A form is known by what it is and by what stands around it, never by its number: the type of its model, the app's own method that takes its submit, its
///         <c>id</c> and <c>name</c>, the names of its fields, the keys above it, and the words of the nearest part of the page that says more than the form does.
///         All of it is the same on every host that runs this build.
///     </para>
///     <para>
///         Two forms that are the same in all of that are both left out: nothing runs rather than the wrong one. So is a form in a row of a table or a list, one
///         with a file, and one whose button does something before it submits or asks first: a browser alone does neither.
///     </para>
/// </remarks>
internal static class PageForms
{
    private const string SubmitMark = "data-rask-on-submit";

    /// <summary>The forms with a handler in <paramref name="html" />; none where the page was drawn without frames.</summary>
    internal static IReadOnlyList<PageForm> Read(string html, ReadOnlySpan<RenderFrame> frames, Component view)
    {
        if (frames.IsEmpty || !html.Contains(SubmitMark, StringComparison.Ordinal))
        {
            return [];
        }

        var elements = ElementsOf(frames);
        List<Found> found = [];
        foreach (var form in elements)
        {
            if (form.Tag is "form" && form[SubmitMark] is { } submit)
            {
                found.Add(Read(form, submit, elements, frames, html, view));
            }
        }

        return
        [
            .. found.Select(one => one.Form with
            {
                Place = one.Look is { } && found.Count(other => string.Equals(other.Look, one.Look, StringComparison.Ordinal) && string.Equals(other.Around, one.Around, StringComparison.Ordinal)) == 1
                    ? Digest(one.Look + "\n" + one.Around)
                    : null,
                Look = one.Look is { } look && found.Count(other => string.Equals(other.Look, look, StringComparison.Ordinal)) == 1 ? Digest(look) : null,
            }),
        ];
    }

    private static Found Read(Element form, string submit, List<Element> elements, ReadOnlySpan<RenderFrame> frames, string html, Component view)
    {
        // The head was written into the page after the walk, so everything behind it stands that much further on than its frame says.
        var at = html.IndexOf($" {SubmitMark}=\"{submit}\"", StringComparison.Ordinal);
        var begins = at < 0 ? -1 : html.LastIndexOf("<form", at, StringComparison.Ordinal);
        var moved = begins - form.Start;
        var inside = begins < 0 ? -1 : HtmlTag.End(html, begins);

        var id = form["id"];
        List<PageControl> controls = [];
        var isWhole = inside > 0;
        foreach (var element in elements)
        {
            // A control may name a form it does not stand in.
            if (element.Tag is not ("input" or "select" or "textarea" or "button") || !(element["form"] is { } named ? id is { Length: > 0 } && string.Equals(named, id, StringComparison.Ordinal) : ReferenceEquals(element.Within, form)))
            {
                continue;
            }

            var control = Control(element, elements, frames, moved);
            isWhole &= HtmlTag.Is(html, control.At, control.Tag);
            controls.Add(control);
        }

        var mayGo = isWhole && !form.IsInARow && !HoldsControlsNobodyDrew(form, frames)
                    && form["action"] is null && string.Equals(form["method"], "post", StringComparison.OrdinalIgnoreCase) && form["data-rask-confirm"] is null
                    && !controls.Exists(static control => control.Type is "file" || (control.NeedsTheRuntime && !control.IsDisabled));
        return new Found(new PageForm(submit, inside, controls), mayGo ? LookOf(form, submit, controls, view) : null, AroundOf(form, frames));
    }

    private static string? LookOf(Element form, string submit, List<PageControl> controls, Component view)
    {
        var over = view.PostedFormOf(submit);
        if ((over is null ? AppHandler.MethodOf(view.HandlerOf(submit)) : over.Takes) is not { } takes)
        {
            return null; // nothing of the app's takes it
        }

        // Each part behind its length, so that no two lists of parts read the same.
        var said = new StringBuilder();
        Say(over?.Over.FullName);
        Say(takes.DeclaringType?.FullName);
        Say(takes.ToString());
        Say(form["id"]);
        Say(form["name"]);
        foreach (var name in controls.Select(static control => control.Name).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            Say(name);
        }

        for (var at = form.Parent; at is not null; at = at.Parent)
        {
            if (at["data-rask-key"] is { } key)
            {
                Say(key);
            }
        }

        return said.ToString();

        void Say(string? part) => said.Append(part?.Length ?? -1).Append(':').Append(part);
    }

    // The words of the nearest part of the page that says more than the form does.
    private static string AroundOf(Element form, ReadOnlySpan<RenderFrame> frames)
    {
        var own = Words(form, frames);
        for (var at = form.Parent; at is not null && at.Tag is not ("body" or "html"); at = at.Parent)
        {
            if (Words(at, frames) is var around && !string.Equals(around, own, StringComparison.Ordinal))
            {
                return around;
            }
        }

        return own;
    }

    private static UInt128 Digest(string identity)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(identity), hash);
        return BinaryPrimitives.ReadUInt128LittleEndian(hash);
    }

    private static PageControl Control(Element element, List<Element> elements, ReadOnlySpan<RenderFrame> frames, int moved)
    {
        var type = (element["type"] ?? (element.Tag is "button" ? "submit" : "text")).ToLowerInvariant();
        return new PageControl
        {
            Tag = element.Tag,
            Type = type,
            Name = element["name"],
            Value = element.Tag is "textarea" ? Words(element, frames, ofAField: true) : element["value"] ?? Unsaid(type),
            IsChecked = element.Has("checked"),
            IsDisabled = element.Has("disabled") || element.IsInADisabledFieldset,
            IsMultiple = element.Has("multiple"),
            IsInvalid = element["aria-invalid"] is "true",
            IsSecret = type is "password" || element.Has("data-rask-secret"),
            Options = element.Tag is "select" ? OptionsOf(element, elements, frames, moved) : [],
            OnInput = element["data-rask-on-input"],
            OnChange = element["data-rask-on-change"],
            NeedsTheRuntime = type is "submit" or "image" && element.Attributes.Exists(static a => a.Name is "data-rask-confirm" || (a.Name.StartsWith("data-rask-on-", StringComparison.Ordinal) && !a.Name.StartsWith("data-rask-on-pointer", StringComparison.Ordinal))),
            At = element.Start + moved,
        };
    }

    private static string Unsaid(string type) => type is "checkbox" or "radio" ? "on" : "";

    private static List<PageOption> OptionsOf(Element select, List<Element> elements, ReadOnlySpan<RenderFrame> frames, int moved)
    {
        List<PageOption> options = [];
        foreach (var option in elements)
        {
            if (option.Tag is "option" && option.IsIn(select))
            {
                options.Add(new PageOption(option["value"] ?? Words(option, frames).Trim(), option.Start + moved, option.Has("selected"), option.Has("disabled") || option.Parent is { Tag: "optgroup" } group && group.Has("disabled")));
            }
        }

        return options;
    }

    // Markup the app wrote as text, or that a script owns, may hold a field no frame tells of.
    private static bool HoldsControlsNobodyDrew(Element form, ReadOnlySpan<RenderFrame> frames)
    {
        for (var i = form.At; i < form.Until; i++)
        {
            ref readonly var frame = ref frames[i];
            if (frame.Opaque || (frame.Kind == RenderFrameKind.Raw && frame.Name is { } raw
                && (raw.Contains("<input", StringComparison.OrdinalIgnoreCase) || raw.Contains("<select", StringComparison.OrdinalIgnoreCase)
                    || raw.Contains("<textarea", StringComparison.OrdinalIgnoreCase) || raw.Contains("<button", StringComparison.OrdinalIgnoreCase))))
            {
                return true;
            }
        }

        return false;
    }

    // What an element says, without what changes by itself: a text box's text, which is a value and the reader's to change, the rows of a list or a table, a time,
    // and whatever announces itself.
    private static string Words(Element element, ReadOnlySpan<RenderFrame> frames, bool ofAField = false)
    {
        var words = new StringBuilder();
        var at = element.At + 1;
        while (at < element.Until)
        {
            ref readonly var frame = ref frames[at];
            if (frame.Kind is RenderFrameKind.Text or RenderFrameKind.Raw)
            {
                words.Append(frame.Name);
            }

            at += frame.Kind == RenderFrameKind.Element && !ofAField && ChangesByItself(frames, at) ? Math.Max(1, frame.SubtreeLength) : 1;
        }

        return words.ToString();
    }

    private static bool ChangesByItself(ReadOnlySpan<RenderFrame> frames, int at)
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

    private static List<Element> ElementsOf(ReadOnlySpan<RenderFrame> frames)
    {
        List<Element> elements = [];
        Element? parent = null;
        for (var i = 0; i < frames.Length; i++)
        {
            while (parent is not null && i >= parent.Until)
            {
                parent = parent.Parent;
            }

            ref readonly var frame = ref frames[i];
            if (frame.Kind == RenderFrameKind.Attribute)
            {
                if (parent is not null && elements[^1] is var last && i < last.Until)
                {
                    last.Attributes.Add((frame.Name ?? "", frame.Value));
                }

                continue;
            }

            if (frame.Kind != RenderFrameKind.Element)
            {
                continue;
            }

            parent = new Element(frame.Name ?? "", i, i + Math.Max(1, frame.SubtreeLength), frame.HtmlStart, parent);
            elements.Add(parent);
            if (parent is { Tag: "legend", Parent: { Tag: "fieldset", FirstLegend: null } fieldset })
            {
                fieldset.FirstLegend = parent;
            }
        }

        return elements;
    }

    private readonly record struct Found(PageForm Form, string? Look, string Around);

    private sealed class Element(string tag, int at, int until, int start, Element? parent)
    {
        internal string Tag => tag;

        internal int At => at;

        internal int Until => until;

        internal int Start => start;

        internal Element? Parent => parent;

        internal List<(string Name, string? Value)> Attributes { get; } = [];

        internal string? this[string name]
        {
            get
            {
                foreach (var (said, value) in Attributes)
                {
                    if (string.Equals(said, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return value ?? "";
                    }
                }

                return null;
            }
        }

        internal Element? Within => tag is "form" ? this : parent?.Within;

        internal bool IsInARow => tag is "tr" or "li" || this["role"] is "row" or "listitem" or "option" || parent?.IsInARow == true;

        internal bool IsInADisabledFieldset
        {
            get
            {
                for (var (inner, outer) = (this, parent); outer is not null; (inner, outer) = (outer, outer.Parent))
                {
                    // Its first legend stays the reader's.
                    if (outer.Tag is "fieldset" && outer.Has("disabled") && !ReferenceEquals(outer.FirstLegend, inner))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        internal Element? FirstLegend { get; set; }

        internal bool Has(string name) => this[name] is not null;

        internal bool IsIn(Element other) => at > other.At && at < other.Until;
    }
}
