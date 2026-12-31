namespace Rask.Core;

/// <summary>Which corner of the window the app's toasts appear in: <c>c.Toasts.At(ToastPosition.TopEnd)</c>, or <c>Rask:Toasts:Position</c> in appsettings.</summary>
/// <remarks>An edge and a place along it. Start and end follow the reading direction, so a right-to-left page mirrors by itself.</remarks>
public enum ToastPosition
{
    /// <summary>The bottom edge, at its reading end. The default.</summary>
    BottomEnd,

    /// <summary>The bottom edge, centred.</summary>
    BottomCenter,

    /// <summary>The bottom edge, at its reading start.</summary>
    BottomStart,

    /// <summary>The top edge, at its reading end.</summary>
    TopEnd,

    /// <summary>The top edge, centred.</summary>
    TopCenter,

    /// <summary>The top edge, at its reading start.</summary>
    TopStart,
}
