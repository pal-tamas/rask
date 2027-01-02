using Rask.Core.Live;

namespace Rask;

/// <summary>The pause a field counts before the page hears what was typed into it. The browser counts it (<c>data-rask-on-pause</c>, rask-input.ts).</summary>
internal static class SearchPause
{
    /// <summary>Before a store is asked.</summary>
    private const int Asked = 150;

    /// <summary>Before a long list the page holds is narrowed: on a server a key is a round trip, so a burst of them is one; in the browser it costs nothing.</summary>
    private static int Narrowed => OperatingSystem.IsBrowser() ? 0 : 100;

    /// <summary>What a text field tells the page, by the attributes it carries: nothing where the browser narrows the list by itself.</summary>
    internal static Dictionary<string, string?> Marks(bool asks, bool narrows, Func<string, Task> hear)
    {
        // The words typed narrow the list and are no answer: a form that asks before it is left does not count them.
        var marks = Pairs.Of(("data-rask-unguarded", null));
        if ((!asks && !narrows) || LiveRenderContext.CurrentSync is not { } live)
        {
            return marks; // with no page behind the render there is no handler to name
        }

        var pause = asks ? Asked : Narrowed;
        if (pause == 0)
        {
            marks["data-rask-on-input"] = live.RegisterHandler(hear);
        }
        else
        {
            marks["data-rask-debounce"] = pause.ToString(CultureInfo.InvariantCulture);
            marks["data-rask-on-pause"] = live.RegisterHandler(hear);
        }

        // It says it waits the moment its question leaves: the reader has waited out the pause already.
        marks["data-rask-loading-now"] = null;
        return marks;
    }
}
