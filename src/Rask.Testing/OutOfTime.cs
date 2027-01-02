using System.Globalization;

namespace Rask.Testing;

/// <summary>What a <c>Settled()</c> says when its time ran out with a render still owed and no work left to name.</summary>
internal static class OutOfTime
{
    /// <summary>The sentence.</summary>
    /// <param name="budget">The time it had, as it is said: <c>5s</c>.</param>
    /// <param name="asked">How many renders in a row were made for nothing but the page asking, each followed by another ask.</param>
    /// <returns>A page that asked again after each of several renders is said to loop; one that asked once, to be out of time.</returns>
    internal static string Say(string budget, int asked) =>
        asked > 1
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"The page did not settle within {budget}: it asks for another render every time it renders ({asked} renders in a row).")
            : $"The page did not settle within {budget}: a render was still owed when the time ran out.";
}
