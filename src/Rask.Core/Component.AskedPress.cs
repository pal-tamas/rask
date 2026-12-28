using System.Diagnostics;
using System.Text.Json;
using Rask.Core.Live;

namespace Rask.Core;

// A YES ACTS ON WHAT THE QUESTION WAS ASKED ABOUT, or on nothing.
//
// `.Confirm(…)` asks in the browser, for as long as the reader takes, over a page that goes on being drawn. The press a
// yes makes again is made on the page as it is by then (rask-confirm.ts), whose handler there may be over another row,
// or over the same row as somebody saved it meanwhile. So the browser says which handler of which
// page it asks about (`asks`, the question's number, and `ago`, the milliseconds since it asked) — once the page is
// drawn anew under the question, or at the yes; a question over a page that stays as it is is asked in silence — and the
// host keeps what that page had: the handler, with what it closed over, the item it was rendered for, and the rows it
// showed. The press names the question (`asked`):
//
//   * the page still has that handler: it runs, as any press does.
//   * it has the same lambda for the same item, over other values — the row was read again: the handler the reader was
//     asked about runs, over the row as it was then. Its version is the one the question was about, so a write over a
//     change nobody saw is refused and told, as every stale write is (ShownVersions).
//   * it has neither: nothing runs, and the reader is told the page changed meanwhile.
//
// One question is kept, the last one asked: a dialog asks one at a time. A press that names another — the page was
// brought back by a new session while the dialog was open — runs nothing and says so.
public abstract partial class Component
{
    private const string AsksName = "asks";
    private const string AskedName = "asked";
    private const string AgoName = "ago";

    // Whether the event is a question being asked, which runs no handler: what it is about is kept for the press after it.
    private bool HeardAsAQuestion(string id, JsonElement payload)
    {
        if (WholeNumber(payload, AsksName) is not { } number)
        {
            return false;
        }

        var root = Live.HandlerState ??= new HandlerState();
        root.Question = About(id, payload, root) is { } about ? about with { Number = number } : null;
        return true;
    }

    private static int? WholeNumber(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var number)
            ? number
            : null;

    private Question? About(string id, JsonElement payload, HandlerState root)
    {
        if (!EventVersion.TryRead(payload, out var sent) || sent is not { } version
            || SlotOf(id, root) is not { } at || at.Component._live?.HandlerState is not { } state)
        {
            return null;
        }

        ref var slot = ref SlotAt(state, at.Slot);
        var seen = (long)version + root.Floor;
        var item = slot.Item;
        if ((IsCurrent(ref slot, seen, root) ? slot.Handler : HeldAt(ref slot, seen, root, out item)) is not { } about)
        {
            return null;
        }

        var siblings = new List<Delegate>();
        var ofItem = 0;
        var issued = Math.Min(1 + (state.Rest?.Length ?? 0), MaxSlotsSearched);
        for (var i = 0; i < issued; i++)
        {
            ref var beside = ref i == 0 ? ref state.Slot0 : ref state.Rest![i - 1];
            var besideItem = beside.Item;
            if ((seen >= beside.Since ? beside.Handler : HeldAt(ref beside, seen, root, out besideItem)) is { } held
                && HandlerSameness.FromOneLambda(about, held))
            {
                siblings.Add(held);
                ofItem += besideItem.Same(item) ? 1 : 0;
            }
        }

        var ago = Math.Max(0, WholeNumber(payload, AgoName) ?? 0);
        var asked = Stopwatch.GetTimestamp() - (long)(ago * (Stopwatch.Frequency / 1000d));
        return new Question(0, at.Component, about, item, siblings, ofItem, ShownThen.On(this, asked));
    }

    // The handler a press names by the question it answers: null when it names none.
    private static bool? TryFindAsked(
        JsonElement payload, Dictionary<string, (Component Owner, Delegate Handler)> map, HandlerState? root,
        out (Component Owner, Delegate Handler) entry)
    {
        entry = default;
        if (WholeNumber(payload, AskedName) is not { } number)
        {
            return null;
        }

        if (root?.Question is not { } question || question.Number != number
            || question.In._live?.HandlerState is not { Forgotten: false } state || !ReferenceEquals(state.MintedUnder, root))
        {
            return false;
        }

        var (about, item) = (question.About, question.Item);
        if (TryFindMoved(state, map, about, item, from: -1, out entry))
        {
            return true;
        }

        var now = OfOneLambda(state, map, about, item);
        entry = (DelegateOwner.Resolve(about) ?? question.In, about);
        if (entry.Owner.IsTornDown)
        {
            return false;
        }

        // The key says which row it is, and the row has one such handler: it is that one, whatever its row holds by now.
        return (item.IsKeyed && now.Count == 1 && question.OfItem == 1)
               || HandlerSameness.Pick(about, question.Siblings, now.ConvertAll(static found => found.Handler), item.IsKeyed) >= 0;
    }

    // What the page showed when the question a press answers was asked; null for a press that answers none.
    private ShownThen? ShownWhenAsked(JsonElement payload) =>
        _live?.HandlerState?.Question is { } question && WholeNumber(payload, AskedName) == question.Number ? question.Shown : null;

    /// <summary>A question asked about a handler, as the page had it then.</summary>
    /// <param name="Number">The browser's number for it.</param>
    /// <param name="In">The component whose slot the handler was in.</param>
    /// <param name="About">The handler.</param>
    /// <param name="Item">The keyed item it was rendered for.</param>
    /// <param name="Siblings">Every handler its lambda made on that page, itself included.</param>
    /// <param name="OfItem">How many of them were rendered for the same item.</param>
    /// <param name="Shown">What the page showed.</param>
    private sealed record Question(
        int Number, Component In, Delegate About, HandlerItem Item, List<Delegate> Siblings, int OfItem, ShownThen? Shown);
}
