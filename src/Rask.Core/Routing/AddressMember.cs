using System.Runtime.CompilerServices;
using Rask.Core.Forms;
using Rask.Core.Live;

namespace Rask.Core.Routing;

/// <summary>
///     A control bound to a page's <c>[QueryParam]</c> member. The member is the address, so what the control writes is the
///     reader's action itself and waits for no other. In a form with a submit of its own the submit is that action, and every
///     member the form wrote moves with it.
/// </summary>
internal static class AddressMember
{
    // The controls drawn in C# (IDeferredBind) that spoke at once when last drawn: an event is heard outside the walk that
    // knows which form they stand in.
    private static readonly ConditionalWeakTable<Component, object> _speaking = [];

    /// <summary>
    ///     A control over <paramref name="member" /> is being drawn: whether it writes the member as it is chosen or typed.
    ///     The page is told where the control stands, whatever the control itself says of when it writes.
    /// </summary>
    internal static bool Drawn(ExpressionAccessor.Accessor member)
    {
        if (member.Target is not Component page || !PageBinder.IsQueryMember(page, member.Property.Name))
        {
            return false;
        }

        var submits = EditContextScope.Current is { Submits: true };
        PageBinder.StandsInForm(page, member.Property.Name, submits);
        return !submits;
    }

    /// <summary>Whether <paramref name="control" /> writes its member as it is chosen because that is the address: as it is being drawn, or as it last was.</summary>
    internal static bool Speaks(IDeferredBind control)
    {
        var drawn = (Component)control;
        if (LiveRenderContext.CurrentSync is null)
        {
            return _speaking.TryGetValue(drawn, out _);
        }

        if (control.Bound is { } bind && Drawn(ExpressionAccessor.Parse(bind)))
        {
            _speaking.AddOrUpdate(drawn, drawn.GetType());
            return true;
        }

        _speaking.Remove(drawn);
        return false;
    }
}
