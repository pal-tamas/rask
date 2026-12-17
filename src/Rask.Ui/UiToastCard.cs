using Rask.Core.Messaging;

namespace Rask;

/// <summary>One toast of a <see cref="UiToast" />: a component of its own, keyed by the toast.</summary>
/// <remarks>
///     Its own component so its handlers are its own. A close drawn by the component that draws every toast took
///     a slot among all of theirs, and a press made on the page before the next toast arrived — a countdown ending
///     as a save was answered — was found again among the handlers of the page after it, where it could close the
///     toast that save had just raised. Keyed by the toast, a card's slots stay with its toast and leave with it:
///     a late press reaches that toast or nothing.
/// </remarks>
internal sealed partial class UiToastCard : Component
{
    /// <summary>What it says.</summary>
    public required ToastMessage Message { get; set; }

    /// <summary>Removes a toast by id: the outlet's own.</summary>
    public Callback<int> Dismiss { get; set; }

    /// <summary>The layout's side of how it is drawn.</summary>
    public required UiToastLook Look { get; set; }

    /// <summary>In a stack, the id of the toast in front of this one; <c>null</c> for the front one.</summary>
    public int? Ahead { get; set; }

    /// <summary>In a stack, how many toasts are in front of this one.</summary>
    public int? Behind { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => UiToast.Dialog(Message, Close, Look, Ahead, Behind ?? 0);

    private Task Close() => Dismiss.Invoke(Message.Id).AsTask();
}
