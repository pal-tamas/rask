using Rask.Core.Globalization;

namespace Rask.Core.Messaging;

// A press from an older page whose item is gone or was replaced: nothing ran, and the person is told why. Rask's own
// sentence (RaskString.HandlerChangedMeanwhile), in Hungarian from Core itself.
internal static class ChangedMeanwhile
{
    private const string English = "This changed meanwhile.";

    internal static void Say() =>
        Toast.TryShow(ToastLevel.Warning, RaskStrings.Get(RaskString.HandlerChangedMeanwhile, English));
}
