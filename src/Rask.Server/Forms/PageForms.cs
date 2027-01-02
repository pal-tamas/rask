using Rask.Core;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>Reads the forms a browser can send alone off the frames of a page that was just drawn.</summary>
/// <remarks>
///     <para>
///         A form is known by what it is and by what stands around it, never by its number: the type of its model, the app's own method that takes its submit, its
///         <c>id</c> and <c>name</c>, the names of its fields, the keys above it, and the words of the nearest part of the page that says more than the form does.
///         All of it is the same on every host that runs this build.
///     </para>
///     <para>
///         Two forms that are the same but for those words are both left out: nothing runs rather than the wrong one. So is a form in a row of a table or a list, one
///         with a file, and one whose button does something before it submits or asks first: a browser alone does neither.
///     </para>
///     <para>
///         Every page with a form is read, for readers with the runtime too. So a form that can't go is left at the first sight of why, forms that look alike are found in
///         one pass, and the words are gathered last, for the few that are left.
///         It still costs a page with one form about three per cent of its memory. That comes back once the server host needs no script of its own for an early submit
///         (<c>EarlySubmit</c>), which every such page carries until then.
///     </para>
/// </remarks>
internal static class PageForms
{
    /// <summary>The most forms of one page that carry a field. Those behind them are answered with the sentence.</summary>
    internal const int Most = 20;

    private const string SubmitMark = " data-rask-on-submit=\"";

    /// <summary>The forms of <paramref name="html" /> a browser can send alone; none where the page was drawn without frames.</summary>
    /// <param name="html">The page.</param>
    /// <param name="frames">The frames of the same render.</param>
    /// <param name="view">The page's root, which knows its handlers.</param>
    /// <param name="withControls">Whether what stands in them is wanted: for a post, which fills them.</param>
    internal static IReadOnlyList<PageForm> Read(string html, ReadOnlySpan<RenderFrame> frames, Component view, bool withControls)
    {
        if (frames.IsEmpty || !html.Contains(SubmitMark, StringComparison.Ordinal) || Find(frames, view) is not { Count: > 0 } found)
        {
            return [];
        }

        using var digest = new FormDigest();
        var alike = new Dictionary<ulong, int>(found.Count);
        foreach (var form in found)
        {
            form.QuickLook = digest.QuickLook(form, frames);
            alike[form.QuickLook] = alike.GetValueOrDefault(form.QuickLook) + 1;
        }

        // The head was written into the page after the walk, so everything behind it stands that much further on than its frame says: as far for every form.
        var mark = html.IndexOf(SubmitMark + found[0].Submit + "\"", StringComparison.Ordinal);
        var moved = (mark < 0 ? -1 : html.LastIndexOf("<form", mark, StringComparison.Ordinal)) - frames[found[0].At].HtmlStart;
        List<PageForm> forms = [];
        foreach (var form in found)
        {
            var begins = frames[form.At].HtmlStart + moved;
            if (alike[form.QuickLook] > 1 || !HtmlTag.Is(html, begins, "form"))
            {
                continue;
            }

            form.Look = digest.OfLook(form, frames);

            forms.Add(new PageForm(form.Submit, digest.OfPlace(form, frames), form.Look)
            {
                Controls = withControls ? PageControls.Read(frames, form, moved) : [],
            });
            if (forms.Count == Most)
            {
                break;
            }
        }

        return forms;
    }

    private static List<FoundForm> Find(ReadOnlySpan<RenderFrame> frames, Component view)
    {
        List<FoundForm> found = [];
        List<int> places = [];
        List<int> elsewhere = [];
        for (var i = 0; i < frames.Length; i++)
        {
            if (frames[i].Kind != RenderFrameKind.Element)
            {
                continue;
            }

            if (frames[i].Name is "form")
            {
                places.Add(i);
            }
            else if (frames.IsControl(i) && frames.Attribute(i, "form") is { Length: > 0 })
            {
                elsewhere.Add(i); // it says which form it belongs to, wherever it stands
            }
        }

        // Down to each form in turn, past everything that holds none.
        List<int> above = [];
        var at = 0;
        foreach (var place in places)
        {
            while (at < place)
            {
                if (frames.Behind(at) <= place)
                {
                    at = frames.Behind(at);
                    continue;
                }

                Leave(above, frames, at);
                above.Add(at);
                at++;
            }

            Leave(above, frames, place);
            if (FoundForm.Read(frames, place, above, view) is { } form)
            {
                found.Add(form);
            }

            at = frames.Behind(place);
        }

        Assign(elsewhere, found, frames);
        found.RemoveAll(static form => form.CantGo);
        return found;
    }

    private static void Assign(List<int> elsewhere, List<FoundForm> found, ReadOnlySpan<RenderFrame> frames)
    {
        foreach (var control in elsewhere)
        {
            var named = frames.Attribute(control, "form");
            if (found.Find(form => string.Equals(form.Id, named, StringComparison.Ordinal)) is { } form && (control < form.At || control >= frames.Behind(form.At)))
            {
                form.AddElsewhere(frames, control);
            }
        }
    }

    // Takes off what has ended before `at`.
    private static void Leave(List<int> above, ReadOnlySpan<RenderFrame> frames, int at)
    {
        while (above.Count > 0 && frames.Behind(above[^1]) <= at)
        {
            above.RemoveAt(above.Count - 1);
        }
    }
}
