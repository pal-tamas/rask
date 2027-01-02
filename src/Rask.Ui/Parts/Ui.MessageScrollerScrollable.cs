namespace Rask;

public static partial class Ui
{
    /// <summary>Which way a list of messages can be scrolled, as <c>OnScrollableChange</c> hears it.</summary>
    /// <param name="Start">Whether there is something above what is seen.</param>
    /// <param name="End">Whether there is something below it. Not while the list follows its end.</param>
    public sealed record MessageScrollerScrollable(bool Start, bool End);
}
