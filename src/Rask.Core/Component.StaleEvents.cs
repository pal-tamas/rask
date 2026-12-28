using System.Globalization;
using System.Text.Json;
using Rask.Core.Diagnostics;
using Rask.Core.Live;

namespace Rask.Core;

// AN EVENT THAT OUTLIVED ITS RENDER reaches the handler it was sent to, or nothing.
//
// A handler id is a slot in its component's walk order, so the handler behind an id can change: a button that
// leaves hands its slot to the next one. An event says which page it was read from (`v`, counted by the pages the
// browser was sent whose handlers had moved), and each slot remembers since which page it has held what it holds.
//
//   * from that page or a later one: the slot's handler is the one the reader saw.
//   * from one of the two pages before: one of the two handlers the slot remembers is. The handler that runs is
//     the one in the page as it is now that is the SAME as it (HandlerSameness), rendered for the SAME keyed item
//     (HandlerItem): in that slot, or in another slot of the same component when the slot was taken by another,
//     or — among the handlers one lambda made — the one its siblings are told apart from it by. Two pages the
//     browser was SENT: a walk whose page repeated the browser's moves the slot but not the browser, and the slot
//     keeps a third handler until its page is sent.
//   * older than that, or nothing the same is left: nothing runs, and the person is told the page changed
//     meanwhile (RaskString.HandlerChangedMeanwhile).
//
// A press acts only on the item it was pressed on: a row replaced by another row, a toast by the next toast, is
// gone, and its press reaches nothing. What runs is always a handler the page has now, so `v` reaches nothing a
// click could not. An event that names no page is read against the page as it is — a frame written by hand, a
// browser holding a client from before this.
public abstract partial class Component
{
    // The most slots of one component searched for a handler that moved.
    private const int MaxSlotsSearched = 4096;

    // Puts the handler a walk reached into its slot, and notes when it is a different one from the last.
    // A handler rendered for another keyed item is another handler, however alike the two closures are.
    private static void Settle(ref HandlerSlot slot, Delegate handler, HandlerItem item, HandlerState root)
    {
        var held = slot.Handler;
        var sameItem = slot.Item.Same(item);
        if (ReferenceEquals(held, handler) && sameItem)
        {
            return;
        }

        var heldItem = slot.Item;
        slot.Handler = handler;
        slot.Item = item;
        if (held is null || (sameItem && handler.Equals(held)))
        {
            return;
        }

        // The same handler made again — the same method over what it reads (HandlerSameness), for the same item — is
        // not a move: the slot keeps the page it has held it since, so a press read from any page of that run reaches
        // it, however many renders a page that renders on its own (progress ticks every few dozen ms) made meanwhile.
        // A slot remembers only the handlers it held before a real change, so without this a press read more than two
        // renders back ran nothing though nothing it reads had changed (TA, 2026-12-17: page 18, now 37).
        var next = root.Version + 1;
        if (sameItem && HandlerSameness.Same(held, handler))
        {
            return;
        }

        root.Moved = true;
        if (slot.Since != next)
        {
            Remember(ref slot, held, heldItem, next);
        }
    }

    // The slot holds another handler from page `since` on: the one it held goes into what it remembers.
    private static void Remember(ref HandlerSlot slot, Delegate held, HandlerItem heldItem, int since)
    {
        slot.Oldest = slot.Older;
        slot.OldestItem = slot.OlderItem;
        slot.OldestSince = slot.OlderSince;
        slot.Older = slot.Before;
        slot.OlderItem = slot.BeforeItem;
        slot.OlderSince = slot.BeforeSince;
        slot.Before = held;
        slot.BeforeItem = heldItem;
        slot.BeforeSince = slot.Since;
        slot.Since = since;
    }

    // `asking` is the batch's question — would this event's handler outlive a render? — which is not a dispatch:
    // an event that finds nothing is counted when it is dispatched, once.
    private bool TryFindHandler(
        string id, JsonElement payload, out (Component Owner, Delegate Handler) entry, bool asking = false)
    {
        entry = default;
        if (Live.Handlers is not { } map || !EventVersion.TryRead(payload, out var sent))
        {
            return false;
        }

        var root = Live.HandlerState;
        if (TryFindAsked(payload, map, root, out entry) is { } fromAsked)
        {
            return fromAsked || (!asking && Missed(root?.Question?.In, 0, sent ?? 0, root, payload));
        }

        if (sent is not { } version)
        {
            return map.TryGetValue(id, out entry);
        }

        if (root is null || SlotOf(id, root) is not { } at || at.Component._live?.HandlerState is not { } state)
        {
            return !asking && Missed(null, 0, version, root, payload);
        }

        ref var slot = ref SlotAt(state, at.Slot);
        var seen = (long)version + root.Floor;
        ForgetKeptPageBefore(root, seen);
        var current = IsCurrent(ref slot, seen, root);
        if (current && map.TryGetValue(id, out entry))
        {
            return true;
        }

        if (TryFindFromKeptPage(id, seen, root, state, at.Slot, map, out entry) is { } fromKept)
        {
            return fromKept || (!asking && Missed(at.Component, at.Slot, version, root, payload));
        }

        var item = slot.Item;
        return ((current ? slot.Handler : HeldAt(ref slot, seen, root, out item)) is { } sought
                && ((!current && TryFindInPlace(ref slot, map, id, sought, item, out entry))
                    || TryFindMoved(state, map, sought, item, at.Slot, out entry)
                    || TryFindAmongSiblings(state, map, sought, item, seen, root, out entry)))
               || (!asking && Missed(at.Component, at.Slot, version, root, payload));
    }

    // The slot an id this root minted names, while its component is still under it and the slot still goes by that id.
    private static (Component Component, int Slot)? SlotOf(string id, HandlerState root) =>
        root.Slots is { } slots
        && slots.TryGetValue(id, out var at)
        && at.Component._live?.HandlerState is { } state
        && ReferenceEquals(state.MintedUnder, root)
        && string.Equals(IssuedSlotId(state, at.Slot), id, StringComparison.Ordinal)
            ? at
            : null;

    // Whether what the slot holds is what page `seen` had in it. The browser has the last page it was sent, and nothing
    // built since is on its way: a walk since then rendered that same page, so the handler there now is the one the
    // reader pressed.
    private static bool IsCurrent(ref HandlerSlot slot, long seen, HandlerState root) =>
        seen >= slot.Since || (seen >= root.Version && !root.Unsent);

    // No handler of the page captured exactly what this one did: a lambda also closes over what its render
    // worked out — a view of the list, a count — and that is new in every render. It is still the same handler
    // when it is the one its siblings, the handlers the same lambda made in the same walk, are told apart from
    // it by: the row, not the view every row shares (HandlerSameness.Pick). Only among the handlers rendered for
    // the item it was rendered for.
    private static bool TryFindAmongSiblings(
        HandlerState state, Dictionary<string, (Component Owner, Delegate Handler)> map, Delegate sought,
        HandlerItem item, long seen, HandlerState root, out (Component Owner, Delegate Handler) entry)
    {
        var then = new List<Delegate>();
        var issued = Math.Min(1 + (state.Rest?.Length ?? 0), MaxSlotsSearched);
        for (var i = 0; i < issued; i++)
        {
            ref var slot = ref i == 0 ? ref state.Slot0 : ref state.Rest![i - 1];
            if ((seen >= slot.Since ? slot.Handler : HeldAt(ref slot, seen, root, out _)) is { } held
                && HandlerSameness.FromOneLambda(sought, held))
            {
                then.Add(held);
            }
        }

        return TryPickAmongSiblings(state, map, sought, item, then, out entry);
    }

    // The same, with what the slots held then read from a page kept whole (Component.KeptPage.cs).
    private static bool TryFindAmongSiblings(
        HandlerState state, Dictionary<string, (Component Owner, Delegate Handler)> map, Delegate sought,
        HandlerItem item, Dictionary<string, (Component Owner, Delegate Handler)> kept,
        out (Component Owner, Delegate Handler) entry)
    {
        var then = new List<Delegate>();
        var issued = Math.Min(1 + (state.Rest?.Length ?? 0), MaxSlotsSearched);
        for (var i = 0; i < issued; i++)
        {
            if (IssuedSlotId(state, i) is { } id
                && kept.TryGetValue(id, out var held)
                && HandlerSameness.FromOneLambda(sought, held.Handler))
            {
                then.Add(held.Handler);
            }
        }

        return TryPickAmongSiblings(state, map, sought, item, then, out entry);
    }

    // Which handler of the page now, among those one lambda made in this component, is the one `sought` was among
    // `then`, the handlers that lambda made on the page it was read from — rendered for the item it was.
    private static bool TryPickAmongSiblings(
        HandlerState state, Dictionary<string, (Component Owner, Delegate Handler)> map, Delegate sought,
        HandlerItem item, List<Delegate> then, out (Component Owner, Delegate Handler) entry)
    {
        entry = default;
        var now = OfOneLambda(state, map, sought, item);
        var picked = HandlerSameness.Pick(sought, then, now.ConvertAll(static found => found.Handler), item.IsKeyed);
        if (picked < 0)
        {
            return false;
        }

        entry = now[picked];
        return true;
    }

    // The handlers of the page now that the lambda `sought` came from made in this component, for the same item.
    private static List<(Component Owner, Delegate Handler)> OfOneLambda(
        HandlerState state, Dictionary<string, (Component Owner, Delegate Handler)> map, Delegate sought, HandlerItem item)
    {
        var now = new List<(Component Owner, Delegate Handler)>();
        var issued = Math.Min(1 + (state.Rest?.Length ?? 0), MaxSlotsSearched);
        for (var i = 0; i < issued; i++)
        {
            ref var slot = ref i == 0 ? ref state.Slot0 : ref state.Rest![i - 1];
            if (i < state.LocalCount
                && slot.Item.Same(item)
                && slot.Id is { } id
                && map.TryGetValue(id, out var here)
                && HandlerSameness.FromOneLambda(sought, here.Handler))
            {
                now.Add(here);
            }
        }

        return now;
    }

    // What the slot held in the page numbered `seen`, when that is one of the two handlers it remembers — or a third,
    // while the walk that last moved the slot made a page the browser was not sent (it already had it): that walk
    // moved the slot and not the browser, so the browser is still only two pages past the third.
    private static Delegate? HeldAt(ref HandlerSlot slot, long seen, HandlerState root, out HandlerItem item)
    {
        if (slot.Before is { } before && seen >= slot.BeforeSince)
        {
            item = slot.BeforeItem;
            return before;
        }

        if (slot.Older is { } older && seen >= slot.OlderSince)
        {
            item = slot.OlderItem;
            return older;
        }

        if (slot.Oldest is { } oldest && seen >= slot.OldestSince && slot.Since > root.Version)
        {
            item = slot.OldestItem;
            return oldest;
        }

        item = default;
        return null;
    }

    // The slot still holds the same handler: proven once, and remembered as held since the older one took it.
    private static bool TryFindInPlace(
        ref HandlerSlot slot, Dictionary<string, (Component Owner, Delegate Handler)> map, string id, Delegate sought,
        HandlerItem item, out (Component Owner, Delegate Handler) entry)
    {
        if (!map.TryGetValue(id, out entry) || !slot.Item.Same(item) || !HandlerSameness.Same(sought, entry.Handler))
        {
            return false;
        }

        if (ReferenceEquals(sought, slot.Before))
        {
            slot.Since = slot.BeforeSince;
            slot.Before = slot.Older;
            slot.BeforeItem = slot.OlderItem;
            slot.BeforeSince = slot.OlderSince;
        }
        else if (ReferenceEquals(sought, slot.Older))
        {
            slot.Since = slot.OlderSince;
            slot.Before = null;
            slot.BeforeItem = default;
        }
        else
        {
            // The third is read only until the slot's page is sent: proven for this event, and not remembered.
            return true;
        }

        slot.Older = null;
        slot.OlderItem = default;
        slot.Oldest = null;
        slot.OldestItem = default;
        return true;
    }

    // A handler that left its slot because one before it left or arrived is in another slot of the same component,
    // rendered for the same item.
    private static bool TryFindMoved(
        HandlerState state, Dictionary<string, (Component Owner, Delegate Handler)> map, Delegate sought,
        HandlerItem item, int from, out (Component Owner, Delegate Handler) entry)
    {
        var count = Math.Min(state.LocalCount, MaxSlotsSearched);
        for (var i = 0; i < count; i++)
        {
            if (i != from
                && SlotAt(state, i).Item.Same(item)
                && IssuedSlotId(state, i) is { } id
                && map.TryGetValue(id, out entry)
                && HandlerSameness.Same(sought, entry.Handler))
            {
                return true;
            }
        }

        entry = default;
        return false;
    }

    // Counted always, told to the person, and said in Development: a click that ran nothing is otherwise invisible.
    // An event the browser raised by itself (a toast's time running out) is nobody's press, and tells nobody — nor does a
    // press that closes something (data-rask-dismiss) that has left the page by then: it is closed.
    private bool Missed(Component? component, int slot, int sent, HandlerState? root, JsonElement payload)
    {
        StaleEvents.CountMissed();
        if (!IsUnasked(payload) && !(component is null && Closes(payload)))
        {
            // Before any handler runs, so nothing of the dispatch is ambient yet: said in the session's own toasts, in
            // its reader's language.
            var services = (RenderHandle as LiveSessionBase)?.EventServices;
            using var culture = Globalization.RaskCultureScope.PushFrom(services);
            Messaging.ChangedMeanwhile.Say(services);
        }

        if (RenderHandle?.IsDevelopment ?? HostMode.IsDevelopmentInScope)
        {
            var handler = component is null
                ? "a handler whose component has left the page"
                : string.Create(CultureInfo.InvariantCulture, $"handler {slot} of {component.GetType().Name}");
            var now = root is null ? 0 : root.Version - root.Floor;
            RaskDiagnostics.Report(
                RaskLogLevel.Information, "Rask.Live",
                string.Create(CultureInfo.InvariantCulture,
                    $"Rask live: an event for {handler} ran nothing. It was read from page {sent}, the page is now {now}, and that handler is no longer there or cannot be shown to be the same one — see https://rask.sh/docs/guides/js-interop-runtime#an-event-that-outlived-its-render"));
        }

        return false;
    }

    private static bool Closes(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty("closes", out var mark) && mark.ValueKind == JsonValueKind.True;

    // An unmounted component's ids name nothing any more, and the root must not keep it alive through them.
    private void ForgetHandlerSlots()
    {
        if (_live?.HandlerState is not { MintedUnder.Slots: { } slots, Forgotten: false } state)
        {
            return;
        }

        state.Forgotten = true;
        for (var i = 0; IssuedSlotId(state, i) is { } id; i++)
        {
            slots.Remove(id);
        }
    }

    // An instance the app kept and shows again renders under the ids it had.
    private static void RememberHandlerSlots(Component component, HandlerState state, HandlerState root)
    {
        state.Forgotten = false;
        var slots = root.Slots ??= new Dictionary<string, (Component, int)>(StringComparer.Ordinal);
        for (var i = 0; IssuedSlotId(state, i) is { } id; i++)
        {
            slots[id] = (component, i);
        }
    }
}
