using Microsoft.JSInterop;

namespace Rask.Core.Live;

/// <summary>How a call to the browser ends when its page is gone: at once, and as no fault of anybody's.</summary>
/// <remarks>
///     A call made after the session has ended throws <see cref="JSDisconnectedException" />. One already on its way is
///     ended through the JS runtime, which can only fail it with a <see cref="JSException" />: told apart by its words.
/// </remarks>
internal static class PageGone
{
    internal const string Told = "The page this call was for is gone, and its session has ended.";

    internal static bool Ended(Exception ex) => ex is JSDisconnectedException or JSException { Message: Told };
}
