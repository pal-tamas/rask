namespace Rask.Core.Forms;

/// <summary>
///     A control that can be drawn disabled and writes through handlers of its own: a hidden field the runtime fills, a
///     thumb, a cell. While it is disabled it writes nothing it is sent (<see cref="FormCommit" />): the browser sends no
///     event for it, so what arrives was written by hand.
/// </summary>
internal interface ILockedControl : INamesDrawnControls
{
    /// <summary>Whether the control is drawn disabled now.</summary>
    bool Locked { get; }

    /// <summary>The name it posts under, said in the log when nothing is bound.</summary>
    string? Name => null;

    /// <summary>Whether <paramref name="control" /> is drawn disabled, and refused for it: the log says so once.</summary>
    /// <param name="control">The control a value arrived for.</param>
    /// <param name="accessor">What it is bound to, if anything.</param>
    internal static bool Refuses(object control, ExpressionAccessor.Accessor? accessor)
    {
        if (control is not ILockedControl { Locked: true } locked)
        {
            return false;
        }

        DisabledHandler.Say(locked.Called, accessor?.PropertyName ?? locked.Name);
        return true;
    }
}
