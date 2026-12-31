namespace Rask.Old;

/// <summary>Where the app's toasts appear, said with this kit's own name for a corner.</summary>
public static class ToastOptionsExtensions
{
    /// <summary>Shows toasts in <paramref name="position" />: <c>c.Toasts.At(Ui.ToastPosition.TopEnd)</c>, as <c>.At(ToastPosition.TopEnd)</c> does.</summary>
    /// <param name="options">The app's.</param>
    /// <param name="position">The corner.</param>
    /// <returns><paramref name="options" />.</returns>
    public static ToastOptions At(this ToastOptions options, Ui.ToastPosition position)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.At((ToastPosition)(int)position); // the same corners in the same order
    }
}
