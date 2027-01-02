namespace Rask;

/// <summary>When a list is windowed, and the measures its window is drawn by.</summary>
internal static class ListWindow
{
    /// <summary>A list of more rows than this draws only the ones its scroll shows.</summary>
    internal const int Above = 100;

    /// <summary>A row's height in pixels until the browser has said it: nova's. A windowed row is held to its look's own height, <c>--list-row-height</c>.</summary>
    internal const int Row = 28;

    /// <summary>What a second line, a row's detail, adds to it: a rem.</summary>
    internal const int Detail = 16;

    /// <summary>The tallest row a browser is believed to have.</summary>
    internal const int TallestRow = 96;

    /// <summary>The list's height before the browser has said it: shadcn's 72 less 9 quarters of a rem.</summary>
    internal const int Height = 252;

    /// <summary>How many rows past either edge of the box are drawn as well, so a scroll or a key finds them there.</summary>
    internal const int Overscan = 10;

    /// <summary>How many rows are asked for at a time: the next page is asked for while the window still has rows to show.</summary>
    internal const int Page = 50;

    /// <summary>The most rows one question asks for, when the reader drags the scrollbar far past the rows found.</summary>
    internal const int MostAsked = 1000;

    /// <summary>The most rows a count makes the list long: under the tallest box a browser draws.</summary>
    internal const int MostCounted = 250_000;

    /// <summary>The most letters type-ahead looks for: more is no reader typing.</summary>
    internal const int MaxTyped = 64;
}
