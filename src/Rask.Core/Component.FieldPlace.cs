using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Core;

public abstract partial class Component
{
    /// <summary>
    ///     Where on the screen the typed field stands whose handler the page registered under <paramref name="id" />: which field it is of its component, within the
    ///     keyed item it was drawn for.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         An input stays what it is on the screen while the page around it changes, and neither its handler's id nor what the handler writes says so. A message that
    ///         appears under a field takes an id, and every id behind it is another field's then. With rows keyed by their place, the input of a row that was removed
    ///         goes on for the next one. In both cases it is still the same field counted from the first, and a row that moves takes its inputs along with its key.
    ///     </para>
    ///     <para>Read off the handlers a walk has put down already: an ordinary render notes nothing for it.</para>
    /// </remarks>
    /// <param name="id">The handler's id, as the browser or this walk names it.</param>
    /// <param name="handler">The handler it reached: another slot's than the id's when a render has moved it since.</param>
    /// <returns>The place; null for a handler no typed field registered, or one that is gone.</returns>
    internal FieldPlace? FieldPlaceOf(string id, Delegate? handler = null)
    {
        if (_live?.HandlerState is not { } root || SlotOf(id, root) is not { } at || at.Component._live?.HandlerState is not { } state)
        {
            return null;
        }

        var slot = at.Slot;
        if (handler is not null && !ReferenceEquals(SlotAt(state, slot).Handler, handler))
        {
            slot = SlotHolding(state, handler);
        }

        if (slot < 0 || SlotAt(state, slot) is not { Handler: { } own } field || !BoundFieldHandlers.IsFieldWrite(own))
        {
            return null;
        }

        var before = 0;
        for (var i = 0; i < slot; i++)
        {
            ref var other = ref SlotAt(state, i);
            if (other.Handler is { } written && BoundFieldHandlers.IsFieldWrite(written) && other.Item.Same(field.Item))
            {
                before++;
            }
        }

        return new FieldPlace(at.Component, field.Item, before);
    }

    private static int SlotHolding(HandlerState state, Delegate handler)
    {
        for (var i = 0; i < state.LocalCount; i++)
        {
            if (ReferenceEquals(SlotAt(state, i).Handler, handler))
            {
                return i;
            }
        }

        return -1;
    }
}
