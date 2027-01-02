namespace Rask.Old;

/// <summary>
///     Where the app's toasts appear and how long they stay, unless the app places a <c>Ui.Toast</c> of its
///     own: <c>c.Toasts.At(Ui.ToastPosition.TopEnd).For(8.Seconds)</c>, or <c>Rask:Toasts</c> in appsettings.
/// </summary>
/// <settings section="Rask:Toasts" page="configuration" says="where toasts appear, and for how long" />
public sealed class ToastOptions
{
    /// <summary>The corner they appear in. The bottom end when unset.</summary>
    public Ui.ToastPosition Position { get; set; } = Ui.ToastPosition.BottomEnd;

    /// <summary>How long a toast shows before it goes by itself. Five seconds when unset; zero keeps every toast.</summary>
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Shows toasts in <paramref name="position" />: <c>.At(Ui.ToastPosition.TopEnd)</c>.</summary>
    /// <param name="position">The corner.</param>
    public ToastOptions At(Ui.ToastPosition position)
    {
        Position = position;
        return this;
    }

    /// <summary>How long a toast shows by default: <c>.For(8.Seconds)</c>; <c>.For(TimeSpan.Zero)</c> keeps them, as Flux's <c>duration: 0</c>.</summary>
    /// <param name="duration">How long; zero for until dismissed.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="duration" /> is negative.</exception>
    public ToastOptions For(TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        Duration = duration;
        return this;
    }
}
