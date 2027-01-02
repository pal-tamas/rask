namespace Rask.Data;

/// <summary>What a store rule's sentence that names a row does when the row cannot be read or worded.</summary>
internal static class StoreSentence
{
    /// <summary>
    ///     Whether <paramref name="failure" />, thrown while reading the row a sentence names or while the app's function
    ///     worded it, leaves the neutral sentence in its place: anything but a cancellation, which is the caller's to see.
    /// </summary>
    /// <remarks>
    ///     The refusal is already decided by then; a second error over it — a read face that is not configured, a column
    ///     the face reads differently, a navigation the app's sentence found null — must never replace it.
    /// </remarks>
    internal static bool Unsaid(Exception failure) => failure is not OperationCanceledException;
}
